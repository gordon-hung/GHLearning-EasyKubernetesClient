# ghlearning-kubernetes-client-sample

[![.NET](https://github.com/gordon-hung/ghlearning-kubernetes-client-sample/actions/workflows/dotnet.yml/badge.svg)](https://github.com/gordon-hung/ghlearning-kubernetes-client-sample/actions/workflows/dotnet.yml) [![codecov](https://codecov.io/github/gordon-hung/ghlearning-kubernetes-client-sample/graph/badge.svg)](https://codecov.io/github/gordon-hung/ghlearning-kubernetes-client-sample)

**English** | [繁體中文](README.zh-TW.md)

An ASP.NET Core Web API that manages a Kubernetes cluster with the official C# client, [KubernetesClient](https://github.com/kubernetes-client/csharp). It lists namespaces and pods, reads node and pod metrics, scales and restarts deployments, and manages HorizontalPodAutoscalers.

## Endpoints

All endpoints are under `/api/K8s`.

| Method | Path | Description |
|---|---|---|
| `GET` | `/api/K8s` | List namespaces |
| `GET` | `/api/K8s/{namespaceName}` | List the pods (with their deployments) in a namespace |
| `GET` | `/api/K8s/Nodes/Metrics` | Node CPU / memory usage (requires metrics-server) |
| `GET` | `/api/K8s/Pods/Metrics` | Pod CPU / memory usage, optionally filtered by `namespaceName` (requires metrics-server) |
| `PATCH` | `/api/K8s/{namespaceName}/{deploymentName}/Replicas` | Scale a deployment |
| `POST` | `/api/K8s/{namespaceName}/{deploymentName}/Restart` | Rolling restart of a deployment |
| `PATCH` | `/api/K8s/{namespaceName}/{deploymentName}/HorizontalPodAutoscaler` | Create or update an HPA |
| `DELETE` | `/api/K8s/{namespaceName}/{deploymentName}/HorizontalPodAutoscaler` | Delete an HPA |

API documentation is served with OpenAPI + Scalar.

## Project structure

| Project | Responsibility |
|---|---|
| `GHLearning.KubernetesClientSample.Core` | `IKubernetesClient` abstraction and models |
| `GHLearning.KubernetesClientSample.Infrastructure` | `KubernetesClient` implementation on top of the `KubernetesClient` package, `KubernetesOptions` |
| `GHLearning.KubernetesClientSample.WebApi` | `KubernetesController`, `Program.cs` |

## Configuration

`appsettings.json`:

```json
"Kubernetes": {
  "KubeconfigPath": "",
  "CurrentContext": ""
}
```

The client is created with `KubernetesClientConfiguration.BuildConfigFromConfigFile(KubeconfigPath, CurrentContext)`. When `KubeconfigPath` is empty it falls back to the default kubeconfig location for the operating system; when `CurrentContext` is empty it falls back to the context named `default`.

## Getting started

Prerequisites: [.NET 11 SDK](https://dotnet.microsoft.com/download) and access to a cluster (for example kind, see [ghlearning-kubernetes-helm](https://github.com/gordon-hung/ghlearning-kubernetes-helm)).

```bash
dotnet build
dotnet test
dotnet run --project src/GHLearning.KubernetesClientSample.WebApi
```

No cluster is needed for the tests: `KubernetesClient` talks to a fake API server on the loopback address, and the Web API uses a substitute.

## About the KubernetesClient library

```sh
dotnet add package KubernetesClient
```

### Authentication / configuration

You can use a standard kubeconfig file through `BuildConfigFromConfigFile`. Most authentication methods are supported; see the [known issues](https://github.com/kubernetes-client/csharp#known-issues) for the exceptions. Inside a cluster, authenticate with the service account through `InClusterConfig`.

### Monitoring

Metrics are built into `HttpClient` through `System.Diagnostics.DiagnosticSource`; see [built-in networking metrics](https://learn.microsoft.com/dotnet/core/diagnostics/built-in-metrics-system-net). How they are collected or exposed is up to the application, see [metrics collection](https://learn.microsoft.com/dotnet/core/diagnostics/metrics-collection).

## For AI agents

See [AGENTS.md](AGENTS.md) for repository conventions and commands.
