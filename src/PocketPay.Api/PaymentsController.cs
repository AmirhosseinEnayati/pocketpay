using Microsoft.AspNetCore.Mvc;
using PocketPay.Application;
using PocketPay.Domain;

namespace PocketPay.Api;

public record CreateWalletRequest(decimal InitialBalance, bool IsVip = false);

[ApiController]
[Route("api")]
public sealed class PaymentsController(Payments payments) : ControllerBase
{
    [HttpPost("wallets")]
    public async Task<IActionResult> Create(CreateWalletRequest request, CancellationToken ct)
    {
        var wallet = await payments.CreateAsync(request.InitialBalance, request.IsVip, ct);
        return CreatedAtAction(nameof(Balance), new { walletId = wallet.Id }, wallet);
    }

    [HttpGet("wallets/{walletId:guid}/balance")]
    public async Task<IActionResult> Balance(Guid walletId, CancellationToken ct)
    {
        var wallet = await payments.GetAsync(walletId, ct);
        return Ok(new { wallet.Id, wallet.Balance });
    }

    [HttpPost("transfer-fees")]
    public Task<TransferQuote> CalculateTransferFee(TransferRequest request, CancellationToken ct) =>
        payments.QuoteAsync(request, ct);

    [HttpPost("transfer-fees/batch")]
    public Task<IReadOnlyList<TransferQuote>> CalculateTransferFees(TransferRequest[] requests, CancellationToken ct) =>
        payments.QuoteBatchAsync(requests, ct);

    [HttpPost("transfers")]
    public async Task<IActionResult> Transfer(TransferRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await payments.TransferAsync(request, ct));
}
