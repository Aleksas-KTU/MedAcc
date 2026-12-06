using Api.DTOs;

namespace Api.Services;

public static class HypermediaService
{
    public static List<LinkDto> ForPatient(int patientId) =>
    [
        new($"/api/patients/{patientId}", "self", "GET"),
        new($"/api/patients/{patientId}", "update", "PUT"),
        new($"/api/patients/{patientId}", "delete", "DELETE"),
        new($"/api/patients/{patientId}/dashboard", "dashboard", "GET"),
        new($"/api/patients/{patientId}/conditions", "conditions", "GET"),
        new($"/api/patients/{patientId}/conditions", "create-condition", "POST")
    ];

    public static List<LinkDto> ForCondition(int conditionId, int patientId) =>
    [
        new($"/api/conditions/{conditionId}", "self", "GET"),
        new($"/api/conditions/{conditionId}", "update", "PUT"),
        new($"/api/conditions/{conditionId}", "delete", "DELETE"),
        new($"/api/patients/{patientId}/conditions/{conditionId}", "scoped-self", "GET"),
        new($"/api/patients/{patientId}", "patient", "GET"),
        new($"/api/conditions/{conditionId}/treatments", "treatments", "GET"),
        new($"/api/conditions/{conditionId}/treatments", "create-treatment", "POST")
    ];

    public static List<LinkDto> ForTreatment(int treatmentId, int conditionId, int patientId) =>
    [
        new($"/api/treatments/{treatmentId}", "self", "GET"),
        new($"/api/treatments/{treatmentId}", "update", "PUT"),
        new($"/api/treatments/{treatmentId}", "delete", "DELETE"),
        new($"/api/conditions/{conditionId}/treatments/{treatmentId}", "scoped-self", "GET"),
        new($"/api/conditions/{conditionId}", "condition", "GET"),
        new($"/api/conditions/{conditionId}/treatments/{treatmentId}/actions", "actions", "GET"),
        new($"/api/conditions/{conditionId}/treatments/{treatmentId}/actions", "create-action", "POST"),
        new($"/api/patients/{patientId}/conditions/{conditionId}/treatments/{treatmentId}/actions", "patient-scoped-actions", "GET")
    ];

    public static List<LinkDto> ForAction(int actionId, int treatmentId, int conditionId, int patientId, bool hasProof) =>
    [
        new($"/api/actions/{actionId}", "self", "GET"),
        new($"/api/actions/{actionId}", "update", "PUT"),
        new($"/api/actions/{actionId}", "delete", "DELETE"),
        new($"/api/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}", "scoped-self", "GET"),
        new($"/api/patients/{patientId}/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}", "patient-scoped-self", "GET"),
        new($"/api/treatments/{treatmentId}", "treatment", "GET"),
        new($"/api/actions/{actionId}/comments", "comments", "GET"),
        new($"/api/actions/{actionId}/comments", "create-comment", "POST"),
        hasProof
            ? new($"/api/actions/{actionId}/proof", "proof", "GET")
            : new($"/api/actions/{actionId}/proof", "upload-proof", "POST"),
        new($"/api/actions/{actionId}/reminders", "reminders", "GET")
    ];

    public static List<LinkDto> ForComment(int commentId, int actionId) =>
    [
        new($"/api/comments/{commentId}", "self", "GET"),
        new($"/api/comments/{commentId}", "update", "PUT"),
        new($"/api/comments/{commentId}", "delete", "DELETE"),
        new($"/api/actions/{actionId}/comments/{commentId}", "scoped-self", "GET"),
        new($"/api/actions/{actionId}", "action", "GET")
    ];

    public static List<LinkDto> ForDrug(int drugId) =>
    [
        new($"/api/drugs/{drugId}", "self", "GET"),
        new($"/api/drugs/{drugId}", "update", "PUT"),
        new($"/api/drugs/{drugId}", "delete", "DELETE"),
        new("/api/drugs", "collection", "GET")
    ];

    public static List<LinkDto> ForProof(int proofId, int actionId) =>
    [
        new($"/api/proofs/{proofId}", "self", "GET"),
        new($"/api/proofs/{proofId}", "update", "PUT"),
        new($"/api/proofs/{proofId}", "delete", "DELETE"),
        new($"/api/actions/{actionId}/proof", "scoped-self", "GET"),
        new($"/api/actions/{actionId}", "action", "GET")
    ];

    public static List<LinkDto> ForReminder(int reminderId, int actionId) =>
    [
        new($"/api/reminders/{reminderId}", "self", "GET"),
        new($"/api/reminders/{reminderId}", "update", "PUT"),
        new($"/api/reminders/{reminderId}", "delete", "DELETE"),
        new($"/api/actions/{actionId}", "action", "GET")
    ];

    public static PagedResponse<T> CreatePagedResponse<T>(
        HttpResponse httpResponse,
        IEnumerable<T> items,
        int page,
        int pageSize,
        int totalCount,
        string basePath)
    {
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);

        httpResponse.Headers["X-Total-Count"] = totalCount.ToString();
        httpResponse.Headers["X-Page"] = page.ToString();
        httpResponse.Headers["X-Page-Size"] = pageSize.ToString();
        httpResponse.Headers["X-Total-Pages"] = totalPages.ToString();

        var links = new List<LinkDto>
        {
            new($"{basePath}?page={page}&pageSize={pageSize}", "self", "GET"),
            new($"{basePath}?page=1&pageSize={pageSize}", "first", "GET"),
            new($"{basePath}?page={totalPages}&pageSize={pageSize}", "last", "GET"),
            new(basePath, "create", "POST")
        };

        if (page > 1)
        {
            links.Add(new($"{basePath}?page={page - 1}&pageSize={pageSize}", "prev", "GET"));
        }

        if (page < totalPages)
        {
            links.Add(new($"{basePath}?page={page + 1}&pageSize={pageSize}", "next", "GET"));
        }

        return new PagedResponse<T>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = totalPages,
            Links = links
        };
    }
}
