using System.Text.Json.Nodes;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapGet("/trace-todo", async () =>
{
    using HttpClient client = new HttpClient();

    try
    {

        HttpResponseMessage response = await client.GetAsync("https://dummyjson.com/posts?limit=10&delay=150");
        response.EnsureSuccessStatusCode();
        var jsonResponse = await response.Content.ReadAsStringAsync();
        JsonNode? parsed = JsonNode.Parse(jsonResponse);
        var userId = parsed?["posts"]?[0]?["userId"];

        var userResponse = await client.GetAsync($"https://dummyjson.com/users/{userId}?delay=250");
        userResponse.EnsureSuccessStatusCode();
        string userJsonResponse = await userResponse.Content.ReadAsStringAsync();
        var t = JsonNode.Parse(userJsonResponse);
        var fullName = $"{t?["firstName"]} {t?["lastName"]}";
        Console.WriteLine($"----fullName---> {fullName}");

        return Results.Ok();
    }
    catch (HttpRequestException e)
    {
        Console.WriteLine($"Request error: {e.Message}");
        return Results.InternalServerError();
    }
});

app.Run();
