using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Produces("application/json")]
public class CommentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public CommentsController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists comments on medication actions with pagination, filtering, and hypermedia.
    /// Supports /api/comments, /api/actions/{actionId}/comments, and /api/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}/comments.
    /// </summary>
    [HttpGet("api/comments")]
    [HttpGet("api/actions/{actionId:int}/comments")]
    [HttpGet("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}/comments")]
    [ProducesResponseType(typeof(PagedResponse<CommentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<CommentDto>>> GetComments(
        [FromRoute] int? conditionId = null,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? actionId = null,
        [FromQuery] int? filterActionId = null,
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

        var targetActionId = actionId ?? filterActionId;
        if (targetActionId.HasValue)
        {
            var action = await _db.Actions
                .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
                .FirstOrDefaultAsync(a => a.Id == targetActionId.Value);

            if (action == null ||
                (treatmentId.HasValue && action.CourseOfTreatmentId != treatmentId.Value) ||
                (conditionId.HasValue && action.CourseOfTreatment.ConditionId != conditionId.Value))
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Action not found in hierarchy",
                    Detail = $"Action with ID {targetActionId.Value} was not found."
                });
            }

            if (!await _accessService.CanViewPatientAdherenceAsync(User, action.CourseOfTreatment.Condition.PatientId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied",
                    Detail = "You are not authorized to view comments for this patient's actions."
                });
            }
        }

        var adherencePatientIds = await _accessService.GetAdherencePatientIdsAsync(User);

        var query = _db.Comments
            .Include(c => c.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .AsQueryable();

        if (targetActionId.HasValue)
        {
            query = query.Where(c => c.ActionId == targetActionId.Value);
        }
        else
        {
            query = query.Where(c => adherencePatientIds.Contains(c.Action.CourseOfTreatment.Condition.PatientId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c => c.TextComent.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(c => c.Date)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        var basePath = conditionId.HasValue && treatmentId.HasValue && actionId.HasValue
            ? $"/api/conditions/{conditionId.Value}/treatments/{treatmentId.Value}/actions/{actionId.Value}/comments"
            : actionId.HasValue
                ? $"/api/actions/{actionId.Value}/comments"
                : "/api/comments";

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, basePath));
    }

    /// <summary>
    /// Gets a specific Comment by ID.
    /// </summary>
    [HttpGet("api/comments/{commentId:int}")]
    [HttpGet("api/actions/{actionId:int}/comments/{commentId:int}")]
    [HttpGet("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}/comments/{commentId:int}")]
    [ProducesResponseType(typeof(CommentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CommentDto>> GetComment(
        int commentId,
        [FromRoute] int? actionId = null,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null)
    {
        var comment = await _db.Comments
            .Include(c => c.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(c => c.Id == commentId);

        if (comment == null ||
            (actionId.HasValue && comment.ActionId != actionId.Value) ||
            (treatmentId.HasValue && comment.Action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && comment.Action.CourseOfTreatment.ConditionId != conditionId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Comment not found",
                Detail = $"Comment with ID {commentId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, comment.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this comment."
            });
        }

        return Ok(MapToDto(comment));
    }

    /// <summary>
    /// Creates a new Comment on a Medication Action, recording the authenticated user's ID and Name as the author.
    /// </summary>
    [HttpPost("api/comments")]
    [HttpPost("api/actions/{actionId:int}/comments")]
    [HttpPost("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}/comments")]
    [ProducesResponseType(typeof(CommentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CommentDto>> CreateComment(
        [FromBody] CreateCommentRequest request,
        [FromRoute] int? actionId = null,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null)
    {
        var targetActionId = actionId ?? request.ActionId;
        if (!targetActionId.HasValue || targetActionId.Value <= 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Missing ActionId",
                Detail = "Provide a valid ActionId in the URL route or request body."
            });
        }

        var action = await _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(a => a.Id == targetActionId.Value);

        if (action == null ||
            (treatmentId.HasValue && action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && action.CourseOfTreatment.ConditionId != conditionId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Action not found",
                Detail = $"Action with ID {targetActionId.Value} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to comment on this patient's actions."
            });
        }

        var currentUserId = PatientAccessService.GetUserId(User)!.Value;
        var currentUserName = PatientAccessService.GetUserName(User);

        var comment = new CommentEntity
        {
            ActionId = action.Id,
            TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(currentUserId, currentUserName, request.TextComment),
            Date = DateTime.UtcNow
        };

        _db.Comments.Add(comment);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetComment), new { commentId = comment.Id }, MapToDto(comment));
    }

    /// <summary>
    /// Updates an existing Comment.
    /// Enforces Lab 2 ownership check: ONLY the comment's original author (by User ID) or Admin can edit it.
    /// </summary>
    [HttpPut("api/comments/{commentId:int}")]
    [HttpPut("api/actions/{actionId:int}/comments/{commentId:int}")]
    [HttpPut("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}/comments/{commentId:int}")]
    [ProducesResponseType(typeof(CommentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CommentDto>> UpdateComment(
        int commentId,
        [FromBody] UpdateCommentRequest request,
        [FromRoute] int? actionId = null,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null)
    {
        var comment = await _db.Comments
            .Include(c => c.Action).ThenInclude(a => a.CourseOfTreatment)
            .FirstOrDefaultAsync(c => c.Id == commentId);

        if (comment == null ||
            (actionId.HasValue && comment.ActionId != actionId.Value) ||
            (treatmentId.HasValue && comment.Action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && comment.Action.CourseOfTreatment.ConditionId != conditionId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Comment not found",
                Detail = $"Comment with ID {commentId} was not found."
            });
        }

        // Lab 2 ID/Ownership check: user cannot edit another user's comment
        if (!PatientAccessService.CanModifyComment(User, comment))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Forbidden: Not comment author",
                Detail = "You can only edit your own comments. Modifying another user's comment is forbidden."
            });
        }

        var (authorId, authorName, _) = PasswordAndRoleHelper.ParseComment(comment.TextComent);
        var effectiveAuthorId = authorId ?? PatientAccessService.GetUserId(User)!.Value;
        var effectiveAuthorName = authorName ?? PatientAccessService.GetUserName(User);

        comment.TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
            effectiveAuthorId, effectiveAuthorName, request.TextComment);

        await _db.SaveChangesAsync();
        return Ok(MapToDto(comment));
    }

    /// <summary>
    /// Deletes a Comment.
    /// Enforces Lab 2 ownership check: ONLY the comment's original author (by User ID) or Admin can delete it.
    /// </summary>
    [HttpDelete("api/comments/{commentId:int}")]
    [HttpDelete("api/actions/{actionId:int}/comments/{commentId:int}")]
    [HttpDelete("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}/comments/{commentId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteComment(
        int commentId,
        [FromRoute] int? actionId = null,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null)
    {
        var comment = await _db.Comments
            .Include(c => c.Action).ThenInclude(a => a.CourseOfTreatment)
            .FirstOrDefaultAsync(c => c.Id == commentId);

        if (comment == null ||
            (actionId.HasValue && comment.ActionId != actionId.Value) ||
            (treatmentId.HasValue && comment.Action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && comment.Action.CourseOfTreatment.ConditionId != conditionId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Comment not found",
                Detail = $"Comment with ID {commentId} was not found."
            });
        }

        // Lab 2 ID/Ownership check: user cannot delete another user's comment
        if (!PatientAccessService.CanModifyComment(User, comment))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Forbidden: Not comment author",
                Detail = "You can only delete your own comments. Deleting another user's comment is forbidden."
            });
        }

        _db.Comments.Remove(comment);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static CommentDto MapToDto(CommentEntity c)
    {
        var (authorUserId, authorName, cleanText) = PasswordAndRoleHelper.ParseComment(c.TextComent);
        return new CommentDto
        {
            Id = c.Id,
            ActionId = c.ActionId,
            AuthorUserId = authorUserId,
            AuthorName = authorName,
            TextComment = cleanText,
            Date = c.Date,
            Links = HypermediaService.ForComment(c.Id, c.ActionId)
        };
    }
}
