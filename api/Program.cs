using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Api;
using Api.Data;
using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// 1. Configure PostgreSQL DataSource with exact enum mappings from agents/db.sql
var useInMemory = string.Equals(builder.Configuration["USE_INMEMORY_DB"], "true", StringComparison.OrdinalIgnoreCase);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=mysecretpassword";

if (useInMemory)
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseInMemoryDatabase("SaitynaiMedicalDb"));
}
else
{
    var nullTranslator = new Npgsql.NameTranslation.NpgsqlNullNameTranslator();
    var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
    dataSourceBuilder.MapEnum<StatusEnum>("status_enum", nullTranslator);
    dataSourceBuilder.MapEnum<ReminderTypeEnum>("reminder_type_enum", nullTranslator);
    var dataSource = dataSourceBuilder.Build();

    builder.Services.AddSingleton(dataSource);
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(dataSource, npgsqlOptions =>
        {
            npgsqlOptions.MapEnum<StatusEnum>("status_enum", nameTranslator: nullTranslator);
            npgsqlOptions.MapEnum<ReminderTypeEnum>("reminder_type_enum", nameTranslator: nullTranslator);
        }));
}

// 2. Register Application Services
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<TwoFactorService>();
builder.Services.AddScoped<PatientAccessService>();
builder.Services.AddHostedService<ReminderBackgroundService>();

// 3. Configure Controllers, JSON Serialization & 400/422 Model Validation Behavior
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Lab 1 Requirement: Return 400 for malformed JSON/request syntax, and 422 for semantic/field validation errors
        options.InvalidModelStateResponseFactory = context =>
        {
            bool isSyntaxOrFormatError = context.ModelState.Keys.Any(k =>
                string.IsNullOrEmpty(k) ||
                k.StartsWith("$") ||
                context.ModelState[k]!.Errors.Any(e =>
                    e.Exception != null ||
                    e.ErrorMessage.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
                    e.ErrorMessage.Contains(" value is not valid", StringComparison.OrdinalIgnoreCase)));

            var statusCode = isSyntaxOrFormatError
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status422UnprocessableEntity;

            var problemDetails = new ValidationProblemDetails(context.ModelState)
            {
                Status = statusCode,
                Title = isSyntaxOrFormatError
                    ? "Bad Request: Malformed payload or invalid parameter format"
                    : "Unprocessable Entity: Domain validation failed",
                Instance = context.HttpContext.Request.Path
            };

            return new ObjectResult(problemDetails)
            {
                StatusCode = statusCode
            };
        };
    });

// 4. Configure JWT Authentication & Role-Based Authorization (Lab 2)
var jwtKey = builder.Configuration["Jwt:Key"] ?? "Saitynai_Medical_Tracker_Super_Secret_Signing_Key_2026_KTU_T120B165!";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "SaitynaiMedicalApi";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "SaitynaiMedicalClient";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            RoleClaimType = "role",
            NameClaimType = JwtRegisteredClaimNames.UniqueName
        };

        options.Events = new JwtBearerEvents
        {
            // Support reading JWT from Authorization header OR HttpOnly cookie
            OnMessageReceived = context =>
            {
                var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(authHeader) &&
                    authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    var candidate = authHeader["Bearer ".Length..].Trim();
                    if (!string.IsNullOrEmpty(candidate) && !candidate.StartsWith("{{"))
                    {
                        context.Token = candidate;
                        return Task.CompletedTask;
                    }
                }

                if (context.Request.Cookies.TryGetValue("access_token", out var cookieToken) &&
                    !string.IsNullOrWhiteSpace(cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            },
            // Reject tokens that were revoked via POST /api/auth/logout or invalidated by an Admin role change
            OnTokenValidated = context =>
            {
                var jwtService = context.HttpContext.RequestServices.GetRequiredService<JwtTokenService>();
                var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
                if (jwtService.IsAccessTokenJtiRevoked(jti))
                {
                    context.Fail("This access token has been revoked.");
                    return Task.CompletedTask;
                }

                if (context.Principal != null)
                {
                    var userId = PatientAccessService.GetUserId(context.Principal);
                    var iatValue = context.Principal.FindFirst(JwtRegisteredClaimNames.Iat)?.Value;
                    if (userId.HasValue && long.TryParse(iatValue, out var iatSeconds))
                    {
                        var issuedAtUtc = DateTimeOffset.FromUnixTimeSeconds(iatSeconds).UtcDateTime;
                        if (jwtService.IsAccessTokenIssuedBeforeInvalidation(userId.Value, issuedAtUtc, jti))
                        {
                            context.Fail("Your session was invalidated due to a role or permission change. Please log in again.");
                        }
                    }
                }

                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Unauthorized",
                    Detail = string.IsNullOrWhiteSpace(context.ErrorDescription)
                        ? "Authentication token is missing, invalid, expired, or has been logged out."
                        : context.ErrorDescription,
                    Instance = context.Request.Path
                };
                await context.Response.WriteAsJsonAsync(problem);
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden",
                    Detail = "You do not have the required role or permission to perform this operation.",
                    Instance = context.Request.Path
                };
                await context.Response.WriteAsJsonAsync(problem);
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddOpenApi();

var app = builder.Build();

// 5. Global Exception Handler — Guarantees no unhandled 500 Internal Server Error is returned
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
        var exception = exceptionFeature?.Error;

        var statusCode = exception switch
        {
            JsonException or BadHttpRequestException or FormatException => StatusCodes.Status400BadRequest,
            ArgumentException => StatusCodes.Status422UnprocessableEntity,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            UnauthorizedAccessException => StatusCodes.Status403Forbidden,
            DbUpdateException => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var detail = app.Environment.IsDevelopment()
            ? (exception?.Message ?? "An error occurred while processing the request.")
            : statusCode switch
            {
                StatusCodes.Status409Conflict => "The operation conflicted with an existing record or constraint.",
                StatusCodes.Status400BadRequest => "The request was malformed or could not be processed.",
                StatusCodes.Status422UnprocessableEntity => "The request failed domain validation.",
                StatusCodes.Status404NotFound => "The requested resource was not found.",
                StatusCodes.Status403Forbidden => "Access is forbidden.",
                _ => "The request could not be processed."
            };

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = statusCode == StatusCodes.Status409Conflict
                ? "Database constraint conflict"
                : "Request could not be processed",
            Detail = detail,
            Instance = context.Request.Path
        };

        await context.Response.WriteAsJsonAsync(problem);
    });
});

app.UseStatusCodePages(async statusCodeContext =>
{
    var response = statusCodeContext.HttpContext.Response;
    if (response.StatusCode == StatusCodes.Status404NotFound && !response.HasStarted)
    {
        response.ContentType = "application/json";
        await response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Endpoint or resource not found",
            Detail = $"The requested URI '{statusCodeContext.HttpContext.Request.Path}' does not exist.",
            Instance = statusCodeContext.HttpContext.Request.Path
        });
    }
    else if (response.StatusCode == StatusCodes.Status405MethodNotAllowed && !response.HasStarted)
    {
        response.ContentType = "application/json";
        await response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status405MethodNotAllowed,
            Title = "HTTP Method Not Allowed",
            Detail = $"HTTP method '{statusCodeContext.HttpContext.Request.Method}' is not supported for '{statusCodeContext.HttpContext.Request.Path}'.",
            Instance = statusCodeContext.HttpContext.Request.Path
        });
    }
});

// 6. Initialize & Seed Database with retry logic for Docker startup
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    const int maxRetries = 10;
    for (int attempt = 1; attempt <= maxRetries; attempt++)
    {
        try
        {
            await DbInitializer.InitializeAndSeedAsync(dbContext, logger);
            break;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Database initialization attempt {Attempt}/{MaxRetries} failed.", attempt, maxRetries);
            if (attempt < maxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }
}

app.MapOpenApi();

// Security headers & strict no-store caching for patient PHI endpoints
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";

    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        context.Response.Headers["Pragma"] = "no-cache";
    }

    await next();
});

var uploadsRoot = Path.Combine(app.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(Path.Combine(uploadsRoot, "proofs"));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads"
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new
{
    application = "Medical Treatment & Accountability Tracker API (KTU T120B165)",
    author = "Aleksas Muliuolis",
    status = "Healthy",
    openApiSpecUrl = "/openapi/v1.json",
    links = new List<LinkDto>
    {
        new("/openapi/v1.json", "openapi-spec", "GET"),
        new("/api/auth/login", "login", "POST"),
        new("/api/auth/register", "register", "POST"),
        new("/api/patients", "patients", "GET"),
        new("/api/conditions", "conditions", "GET"),
        new("/api/treatments", "treatments", "GET"),
        new("/api/actions", "actions", "GET"),
        new("/api/drugs", "drugs", "GET"),
        new("/api/comments", "comments", "GET"),
        new("/api/proofs", "proofs", "GET"),
        new("/api/reminders", "reminders", "GET")
    }
}));

app.MapControllers();

app.Run();

public partial class Program { }
