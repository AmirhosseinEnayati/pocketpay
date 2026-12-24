namespace PocketPay.Domain;

public sealed class Wallet
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public decimal Balance { get; private set; }
    public bool IsVip { get; private set; }

    private Wallet() { }

    public Wallet(decimal initialBalance, bool isVip = false)
    {
        ValidateMoney(initialBalance);
        Balance = initialBalance;
        IsVip = isVip;
    }

    private static void ValidateMoney(decimal value)
    {
        if (value < 0 || value > 9_999_999_999_999_999.99m || decimal.Round(value, 2) != value)
            throw new PaymentException("Use a non-negative amount with at most 16 integer and 2 fractional digits.");
    }

    public TransferQuote Quote(Wallet destination, decimal amount)
    {
        if (Id == destination.Id)
            throw new PaymentException("Source and destination must differ.");
        ValidateMoney(amount);
        if (amount == 0)
            throw new PaymentException("Transfer amount must be positive.");

        var fee = IsVip ? 10_000m : Math.Min(20_000m, decimal.Round(amount * 0.01m, 2, MidpointRounding.AwayFromZero));
        return new TransferQuote(amount, fee);
    }

    public Transfer TransferTo(Wallet destination, decimal amount)
    {
        var quote = Quote(destination, amount);
        if (Balance < quote.TotalAmount)
            throw new PaymentException("Insufficient balance including the fee.");

        ValidateMoney(destination.Balance + amount);
        Balance -= quote.TotalAmount;
        destination.Balance += amount;
        return new Transfer(Id, destination.Id, amount, quote.Fee);
    }
}

public sealed class PaymentException(string message) : Exception(message);

public sealed record TransferQuote(decimal Amount, decimal Fee)
{
    public decimal TotalAmount => Amount + Fee;
}

public sealed record Transfer(Guid SourceWalletId, Guid DestinationWalletId, decimal Amount, decimal Fee)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
