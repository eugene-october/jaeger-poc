# Jaeger POC

## Quick Start

```bash
docker compose up --build
```

This starts both Jaeger and the .NET app on a shared Docker network.

| Service | URL |
|---------|-----|
| App (API) | http://localhost:8080 |
| Jaeger UI | http://localhost:16686 |

## Test

```bash
curl http://localhost:8080/trace-todo
```

Then open http://localhost:16686, select service `MyJaegerPoc`, and search for traces to see the step-by-step timeline.