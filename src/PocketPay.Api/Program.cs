using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PocketPay.Application;
using PocketPay.Domain;
using PocketPay.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService("PocketPay.Api"))
        .WithTracing(tracing => tracing
            .AddAspNetCoreInstrumentation()
            .AddSqlClientInstrumentation()
            .AddOtlpExporter())
        .WithMetrics(metrics => metrics
            .AddMeter("Microsoft.AspNetCore.Hosting", "System.Runtime", "Microsoft.EntityFrameworkCore")
            .AddOtlpExporter());
}

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<Payments>();
builder.Services.AddScoped<IPaymentStore>(sp => sp.GetRequiredService<PaymentDb>());
builder.Services.AddDbContext<PaymentDb>((sp, options) =>
    options.UseSqlServer(sp.GetRequiredService<IConfiguration>().GetConnectionString("PocketPay")
        ?? @"Server=(localdb)\MSSQLLocalDB;Database=PocketPay;Integrated Security=true;TrustServerCertificate=true;Password=DemoOnly!q7V4"));

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<PaymentDb>().Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex) when (ex is PaymentException or WalletNotFoundException or BalanceChangedException)
    {
        var problem = ex switch
        {
            WalletNotFoundException => Results.Problem("Wallet not found.", statusCode: 404),
            BalanceChangedException => Results.Problem(ex.Message, statusCode: 409),
            _ => Results.Problem(ex.Message, statusCode: 400)
        };
        await problem.ExecuteAsync(context);
    }
});
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.Run();

public partial class Program { }
