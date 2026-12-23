# ghlearning-kubernetes-client-sample

[![.NET](https://github.com/gordon-hung/ghlearning-kubernetes-client-sample/actions/workflows/dotnet.yml/badge.svg)](https://github.com/gordon-hung/ghlearning-kubernetes-client-sample/actions/workflows/dotnet.yml) [![codecov](https://codecov.io/github/gordon-hung/ghlearning-kubernetes-client-sample/graph/badge.svg)](https://codecov.io/github/gordon-hung/ghlearning-kubernetes-client-sample)

[English](README.md) | **繁體中文**

以官方 C# 用戶端 [KubernetesClient](https://github.com/kubernetes-client/csharp) 管理 Kubernetes 叢集的 ASP.NET Core Web API。可列出 namespace 與 pod、讀取 node 與 pod 指標、調整 deployment 副本數與重新啟動，並管理 HorizontalPodAutoscaler。

## 端點

所有端點都位於 `/api/K8s` 之下。

| 方法 | 路徑 | 說明 |
|---|---|---|
| `GET` | `/api/K8s` | 列出 namespace |
| `GET` | `/api/K8s/{namespaceName}` | 列出 namespace 內的 pod（含所屬 deployment） |
| `GET` | `/api/K8s/Nodes/Metrics` | Node 的 CPU／記憶體用量（需要 metrics-server） |
| `GET` | `/api/K8s/Pods/Metrics` | Pod 的 CPU／記憶體用量，可用 `namespaceName` 篩選（需要 metrics-server） |
| `PATCH` | `/api/K8s/{namespaceName}/{deploymentName}/Replicas` | 調整 deployment 副本數 |
| `POST` | `/api/K8s/{namespaceName}/{deploymentName}/Restart` | 滾動重新啟動 deployment |
| `PATCH` | `/api/K8s/{namespaceName}/{deploymentName}/HorizontalPodAutoscaler` | 建立或更新 HPA |
| `DELETE` | `/api/K8s/{namespaceName}/{deploymentName}/HorizontalPodAutoscaler` | 刪除 HPA |

API 文件以 OpenAPI + Scalar 提供。

## 專案結構

| 專案 | 職責 |
|---|---|
| `GHLearning.KubernetesClientSample.Core` | `IKubernetesClient` 抽象與模型 |
| `GHLearning.KubernetesClientSample.Infrastructure` | 以 `KubernetesClient` 套件實作的 `KubernetesClient`、`KubernetesOptions` |
| `GHLearning.KubernetesClientSample.WebApi` | `KubernetesController`、`Program.cs` |

## 設定

`appsettings.json`：

```json
"Kubernetes": {
  "KubeconfigPath": "",
  "CurrentContext": ""
}
```

用戶端以 `KubernetesClientConfiguration.BuildConfigFromConfigFile(KubeconfigPath, CurrentContext)` 建立。`KubeconfigPath` 留空時會使用作業系統預設的 kubeconfig 位置；`CurrentContext` 留空時會使用名為 `default` 的 context。

## 快速開始

需求：[.NET 11 SDK](https://dotnet.microsoft.com/download) 與可存取的叢集（例如 kind，參見 [ghlearning-kubernetes-helm](https://github.com/gordon-hung/ghlearning-kubernetes-helm)）。

```bash
dotnet build
dotnet test
dotnet run --project src/GHLearning.KubernetesClientSample.WebApi
```

執行測試不需要叢集：`KubernetesClient` 連到本機 loopback 上的假 API 伺服器，Web API 則使用替身。

## 關於 KubernetesClient 函式庫

```sh
dotnet add package KubernetesClient
```

### 驗證／設定

可透過 `BuildConfigFromConfigFile` 使用標準 kubeconfig 檔案。大多數驗證方式都有支援，例外情況請見 [known issues](https://github.com/kubernetes-client/csharp#known-issues)。在叢集內可透過 `InClusterConfig` 以 service account 驗證。

### 監控

指標透過 `System.Diagnostics.DiagnosticSource` 內建於 `HttpClient`，請參考 [內建網路指標](https://learn.microsoft.com/dotnet/core/diagnostics/built-in-metrics-system-net)。要如何收集或公開這些指標由應用程式決定，請參考 [指標收集](https://learn.microsoft.com/dotnet/core/diagnostics/metrics-collection)。

## 給 AI agent

儲存庫慣例與指令請見 [AGENTS.md](AGENTS.md)。
