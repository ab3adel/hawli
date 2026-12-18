using System.ComponentModel.DataAnnotations;
using Hawli.BuildingBlocks.Contracts;

namespace Hawli.ApiGateway.Ingestion;

public sealed record SubmitPostRequest(
    [Required, MinLength(1), MaxLength(10000)] string Story,
    [Range(1, 100_000_000)] decimal GoalAmount,
    [StringLength(3, MinimumLength = 3)] string? Currency = "USD",
    [MaxLength(200)] string? Title = null,
    DateTimeOffset? Deadline = null,
    IReadOnlyList<PostMediaItem>? MediaItems = null,
    [MaxLength(500)] string? PaypalLink = null,
    [MaxLength(64)] string? BankIban = null,
    [MaxLength(500)] string? BankDetails = null);

public sealed record SubmitPostResponse(
    Guid SubmissionId,
    string Status);
