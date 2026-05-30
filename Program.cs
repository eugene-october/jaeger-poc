using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json.Nodes;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

var activitySource = new ActivitySource("MyJaegerPoc");
var meter = new Meter("MyJaegerPoc", "1.0.0");
var requestCounter = meter.CreateCounter<long>("app.trace_todo.requests", "requests", "Number of trace-todo endpoint invocations");
var requestDuration = meter.CreateHistogram<double>("app.trace_todo.duration", "ms", "Duration of trace-todo endpoint");

var otlpEndpoint = builder.Configuration["OtlpEndpoint"] ?? "http://localhost:4317";

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource
        .AddService(
            serviceName: "MyJaegerPoc",
            serviceVersion: "1.0.0"))
    .WithTracing(tracing => tracing
        .AddSource("MyJaegerPoc")
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter(options =>
        {
            options.Endpoint = new Uri(otlpEndpoint);
            options.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
        }))
    .WithMetrics(metrics => metrics
        .AddMeter("MyJaegerPoc")
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter((exporterOptions, readerOptions) =>
        {
            exporterOptions.Endpoint = new Uri(otlpEndpoint);
            exporterOptions.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
            readerOptions.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 10000;
            readerOptions.TemporalityPreference = MetricReaderTemporalityPreference.Delta;
        }));

var app = builder.Build();

app.Urls.Add("http://0.0.0.0:8080");

app.MapGet("/trace-todo", async () =>
{
    var start = Stopwatch.GetTimestamp();
    requestCounter.Add(1);
    using var activity = activitySource.StartActivity("trace-todo-handler");
    using HttpClient client = new HttpClient();

    try
    {
        int? userId = null;

        using (Activity? fetchPostsSpan = activitySource.StartActivity("fetch-posts"))
        {
            var httpResponse = await client.GetAsync("https://dummyjson.com/posts?limit=10&delay=150");
            httpResponse.EnsureSuccessStatusCode();
            var jsonResponse = await httpResponse.Content.ReadAsStringAsync();

            fetchPostsSpan?.SetTag("http.status_code", (int)httpResponse.StatusCode);

            JsonNode? parsed = JsonNode.Parse(jsonResponse);
            userId = (int?)parsed?["posts"]?[0]?["userId"];

            fetchPostsSpan?.SetTag("posts.user_id", userId);
        }

        string? fullName = null;

        using (Activity? fetchUserSpan = activitySource.StartActivity("fetch-user"))
        {
            fetchUserSpan?.SetTag("user.id", userId);
            var userResponse = await client.GetAsync($"https://dummyjson.com/users/{userId}?delay=250");
            userResponse.EnsureSuccessStatusCode();

            fetchUserSpan?.SetTag("http.status_code", (int)userResponse.StatusCode);

            string userJsonResponse = await userResponse.Content.ReadAsStringAsync();
            var user = JsonNode.Parse(userJsonResponse);
            fullName = $"{user?["firstName"]} {user?["lastName"]}";

            fetchUserSpan?.SetTag("user.full_name", fullName);
        }

        using (Activity? validateDataSpan = activitySource.StartActivity("validate-data"))
        {
            await Task.Delay(100);
            validateDataSpan?.SetTag("validation.result", "valid");
        }

        using (Activity? enrichDataSpan = activitySource.StartActivity("enrich-data"))
        {
            await Task.Delay(200);
            enrichDataSpan?.SetTag("enrichment.user_id", userId);
            enrichDataSpan?.SetTag("enrichment.full_name", fullName);
        }

        using (Activity? transformResponseSpan = activitySource.StartActivity("transform-response"))
        {
            await Task.Delay(150);
            transformResponseSpan?.SetTag("transform.format", "json");
        }

        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        requestDuration.Record(elapsed);

        return Results.Ok(new { fullName });
    }
    catch (HttpRequestException e)
    {
        Console.WriteLine($"Request error: {e.Message}");
        activity?.SetStatus(ActivityStatusCode.Error, e.Message);
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        requestDuration.Record(elapsed, new KeyValuePair<string, object?>("error", true));

        return Results.InternalServerError();
    }
});

app.Run();
