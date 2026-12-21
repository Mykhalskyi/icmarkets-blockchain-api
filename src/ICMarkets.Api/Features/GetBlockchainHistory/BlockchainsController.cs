using ICMarkets.Api.Features.GetBlockchainHistory;
using ICMarkets.Api.Common.Messaging;
using ICMarkets.Api.Common.Chains;
using Microsoft.AspNetCore.Mvc;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

[ApiController]
[Route("api/blockchains")]
public sealed class BlockchainsController(
    IQueryHandler<GetBlockchainHistoryQuery, HistoryPage> historyHandler) : ControllerBase
{
    /// <summary>History of the data stored for one blockchain, newest <c>createdAt</c> first.</summary>
    /// <remarks>
    /// Supported chains: <c>eth/main</c>, <c>dash/main</c>, <c>btc/main</c>, <c>btc/test3</c>, <c>ltc/main</c>.
    /// Data is collected in the background; a snapshot is stored whenever BlockCypher's response differs from the last stored one.
    /// To read further back, pass the <c>nextCursor</c> of a page as <c>cursor</c>; it is null on the last page.
    /// </remarks>
    /// <param name="coin">Coin, e.g. <c>btc</c>.</param>
    /// <param name="chain">Chain, e.g. <c>main</c> or <c>test3</c>.</param>
    /// <param name="request">Page size and the cursor of the page to continue after.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{coin}/{chain}/history")]
    [ProducesResponseType<HistoryPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HistoryPage>> GetHistory(
        string coin, string chain, [FromQuery] HistoryRequest request, CancellationToken cancellationToken)
    {
        var definition = SupportedChains.Find($"{coin}/{chain}");
        if (definition is null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Unknown blockchain",
                Detail = $"'{coin}/{chain}' is not supported. Supported: {string.Join(", ", SupportedChains.All.Select(c => c.Key))}."
            });
        }

        HistoryCursor? after = null;
        if (request.Cursor is not null)
        {
            if (!HistoryCursor.TryParse(request.Cursor, out var parsed))
            {
                ModelState.AddModelError(nameof(request.Cursor), "The cursor is not valid. Use the nextCursor of a previous page.");
                return ValidationProblem(ModelState);
            }

            after = parsed;
        }

        var result = await historyHandler.HandleAsync(
            new GetBlockchainHistoryQuery(definition.Key, request.Limit, after), cancellationToken);
        return Ok(result);
    }
}
