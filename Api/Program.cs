var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Add CORS to allow requests from the Blazor app
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("https://localhost:7013", "http://localhost:5136")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors();

// Endpoint that echoes back the user identity from the header
app.MapGet("/echo-user", (HttpContext context) =>
{
    var userIdentityName = context.Request.Headers["X-USER-IDENTITY-NAME"].FirstOrDefault();
    var authSource = context.Request.Headers["X-AUTH-SOURCE"].FirstOrDefault();

    Console.WriteLine($"Received request - User: {userIdentityName}, Source: {authSource}");

    return Results.Ok(new
    {
        ReceivedUserIdentity = userIdentityName ?? "(not received)",
        AuthSource = authSource ?? "(not specified)",
        Timestamp = DateTime.UtcNow,
        Message = userIdentityName is not null && userIdentityName != "Anonymous"
            ? $"Success! User '{userIdentityName}' identified via {authSource}"
            : "No authenticated user"
    });
})
.WithName("EchoUser");

app.Run();
