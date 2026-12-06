using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController]
[Route("api/drugs")]
[Authorize]
[Produces("application/json")]
public class DrugsController : ControllerBase
{
    private readonly AppDbContext _db;

    public DrugsController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Lists pharmaceutical drugs from the catalog with pagination, search filtering, and hypermedia.
    /// Accessible to all authenticated users.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<DrugDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DrugDto>>> GetDrugs(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid pagination parameters",
                Detail = "Page must be >= 1 and pageSize must be between 1 and 100."
            });
        }

        var query = _db.Drugs.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(d =>
                d.Name.ToLower().Contains(term) ||
                (d.MakeUp != null && d.MakeUp.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(d => d.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, "/api/drugs"));
    }

    /// <summary>
    /// Retrieves a specific Drug by ID.
    /// </summary>
    [HttpGet("{drugId:int}")]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DrugDto>> GetDrug(int drugId)
    {
        var drug = await _db.Drugs.FirstOrDefaultAsync(d => d.Id == drugId);
        if (drug == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Drug not found",
                Detail = $"Drug with ID {drugId} was not found."
            });
        }

        return Ok(MapToDto(drug));
    }

    /// <summary>
    /// Registers a new Drug in the pharmaceutical catalog. Restricted to Doctor or Admin role.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = $"{AppRoles.Doctor},{AppRoles.Admin}")]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DrugDto>> CreateDrug([FromBody] CreateDrugRequest request)
    {
        var drug = new DrugEntity
        {
            Name = request.Name.Trim(),
            MakeUp = request.MakeUp?.Trim()
        };

        _db.Drugs.Add(drug);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetDrug), new { drugId = drug.Id }, MapToDto(drug));
    }

    /// <summary>
    /// Updates an existing Drug in the catalog. Restricted to Doctor or Admin role.
    /// </summary>
    [HttpPut("{drugId:int}")]
    [Authorize(Roles = $"{AppRoles.Doctor},{AppRoles.Admin}")]
    [ProducesResponseType(typeof(DrugDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DrugDto>> UpdateDrug(int drugId, [FromBody] UpdateDrugRequest request)
    {
        var drug = await _db.Drugs.FirstOrDefaultAsync(d => d.Id == drugId);
        if (drug == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Drug not found",
                Detail = $"Drug with ID {drugId} was not found."
            });
        }

        drug.Name = request.Name.Trim();
        drug.MakeUp = request.MakeUp?.Trim();

        await _db.SaveChangesAsync();
        return Ok(MapToDto(drug));
    }

    /// <summary>
    /// Deletes a Drug from the catalog. Restricted to Doctor or Admin role.
    /// </summary>
    [HttpDelete("{drugId:int}")]
    [Authorize(Roles = $"{AppRoles.Doctor},{AppRoles.Admin}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDrug(int drugId)
    {
        var drug = await _db.Drugs.FirstOrDefaultAsync(d => d.Id == drugId);
        if (drug == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Drug not found",
                Detail = $"Drug with ID {drugId} was not found."
            });
        }

        _db.Drugs.Remove(drug);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static DrugDto MapToDto(DrugEntity d) => new()
    {
        Id = d.Id,
        Name = d.Name,
        MakeUp = d.MakeUp,
        Links = HypermediaService.ForDrug(d.Id)
    };
}
