using CommonUnderstanding.Services.Social;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://0.0.0.0:8080");

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapPost("/classify", (SchwartzClassifierRequest? request) =>
{
    if (request?.ArgumentValues is null)
        return Results.BadRequest(new { error = "ArgumentValues is required." });

    if (request.ArgumentValues.Count > 10_000)
        return Results.BadRequest(new { error = "At most 10,000 argument records are accepted." });

    var vector = SchwartzVectorCalculator.Compute(request.ArgumentValues);
    return Results.Ok(new SchwartzClassifierResponse(vector));
});

app.Run();
