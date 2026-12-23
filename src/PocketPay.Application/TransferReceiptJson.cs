using System.Text;
using System.Text.Json;
using PocketPay.Domain;

namespace PocketPay.Application;

public static class TransferReceiptJson
{
    public static string Serialize(Transfer transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);

        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);

        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", 1);

        writer.WriteStartObject("transfer");
        writer.WriteString("id", transfer.Id);
        writer.WriteString("createdAt", transfer.CreatedAt);
        writer.WriteEndObject();

        writer.WriteStartObject("wallets");
        writer.WriteString("source", transfer.SourceWalletId);
        writer.WriteString("destination", transfer.DestinationWalletId);
        writer.WriteEndObject();

        writer.WriteStartObject("amounts");
        writer.WriteString("unit", "toman");
        writer.WriteNumber("transferred", transfer.Amount);
        writer.WriteNumber("fee", transfer.Fee);
        writer.WriteNumber("totalDebited", transfer.Amount + transfer.Fee);
        writer.WriteEndObject();

        writer.WriteStartObject("summary");
        writer.WriteBoolean("hasFee", transfer.Fee != 0m);
        writer.WriteNumber("totalCredited", transfer.Amount);
        writer.WriteEndObject();

        writer.WriteEndObject();
        writer.Flush();

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
