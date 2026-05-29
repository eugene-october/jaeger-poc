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

const string otlpEndpoint = "http://localhost:4317";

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

app.UseHttpsRedirection();

app.MapGet("/trace-todo", async () =>
{
    var start = Stopwatch.GetTimestamp();
    requestCounter.Add(1);
    using var activity = activitySource.StartActivity("trace-todo-handler");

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

        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        requestDuration.Record(elapsed);

        return Results.Ok(new { fullName });
    }
    catch (HttpRequestException e)
    {
        Console.WriteLine($"Request error: {e.Message}");
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        requestDuration.Record(elapsed, new KeyValuePair<string, object?>("error", true));

        return Results.InternalServerError();
    }
});

app.Run();