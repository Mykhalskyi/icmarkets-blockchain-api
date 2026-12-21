using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

/// <summary>Parameters of the history endpoint; validated automatically (HTTP 400 on violation).</summary>
public sealed class HistoryRequest
{
    /// <summary>Items per page (1-100).</summary>
    [FromQuery(Name = "limit")]
    [Range(1, 100)]
    public int Limit { get; init; } = 20;

    /// <summary>The <c>nextCursor</c> of the previous page. Omit it to start with the newest snapshot.</summary>
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }
}
