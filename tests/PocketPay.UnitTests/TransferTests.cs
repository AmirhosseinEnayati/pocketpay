using PocketPay.Domain;

namespace PocketPay.UnitTests;

public class TransferTests
{
    [Theory]
    [InlineData(100, false, 1)]
    [InlineData(1999999, false, 19999.99)]
    [InlineData(2000000, false, 20000)]
    [InlineData(2000001, false, 20000)]
    [InlineData(3000000, true, 0)]
    [InlineData(0.50, false, 0.01)]
    public void QuoteAppliesFeePolicy(decimal amount, bool vip, decimal fee)
    {
        var quote = new Wallet(0, vip).Quote(new Wallet(0), amount);
        Assert.Equal(fee, quote.Fee);
        Assert.Equal(amount + fee, quote.TotalAmount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(0.001)]
    public void RejectsInvalidAmount(decimal amount) =>
        Assert.Throws<PaymentException>(() => new Wallet(100).TransferTo(new Wallet(0), amount));

    [Fact]
    public void RejectsSelfTransfer()
    {
        var wallet = new Wallet(100);
        Assert.Throws<PaymentException>(() => wallet.TransferTo(wallet, 1));
        Assert.Equal(100, wallet.Balance);
    }

    [Fact]
    public void InsufficientFeeLeavesBothBalancesUnchanged()
    {
        var source = new Wallet(100.99m);
        var destination = new Wallet(20);
        Assert.Throws<PaymentException>(() => source.TransferTo(destination, 100));
        Assert.Equal(100.99m, source.Balance);
        Assert.Equal(20, destination.Balance);
    }

    [Theory]
    [InlineData(false, 101)]
    [InlineData(true, 100)]
    public void ExactBalanceIsEnough(bool vip, decimal balance)
    {
        var source = new Wallet(balance, vip);
        var destination = new Wallet(10);
        var transfer = source.TransferTo(destination, 100);
        Assert.Equal(balance - 100, transfer.Fee);
        Assert.Equal(0, source.Balance);
        Assert.Equal(110, destination.Balance);
    }
}
