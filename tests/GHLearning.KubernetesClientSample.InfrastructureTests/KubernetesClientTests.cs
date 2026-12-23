using System.Text.Json.Nodes;
using GHLearning.KubernetesClientSample.Core;

namespace GHLearning.KubernetesClientSample.InfrastructureTests;

public sealed class KubernetesClientTests : IAsyncLifetime
{
	private const string Deployment = "/apis/apps/v1/namespaces/demo/deployments/web";
	private const string Autoscalers = "/apis/autoscaling/v2/namespaces/demo/horizontalpodautoscalers";

	private readonly FakeKubernetesApi _api = new();

	public Task InitializeAsync() => _api.InitializeAsync();

	public Task DisposeAsync() => _api.DisposeAsync();

	[Fact]
	public async Task ListNamespace_Maps_Name_Status_And_Labels()
	{
		_api.Respond("GET /api/v1/namespaces", 200, """
			{ "kind": "NamespaceList", "apiVersion": "v1", "items": [ { "metadata": { "name": "demo", "labels": { "team": "a" } }, "status": { "phase": "Active" } } ] }
			""");

		var actual = Assert.Single(await _api.Client.ListNamespaceAsync().ToArrayAsync());

		Assert.Equal("demo", actual.Name);
		Assert.Equal("Active", actual.Status);
		Assert.Equal("a", actual.Labels["team"]);
	}

	[Fact]
	public async Task ListNamespacedPod_Maps_Container_Resources()
	{
		_api.Respond("GET /api/v1/namespaces/demo/pods", 200, """
			{
				"kind": "PodList", "apiVersion": "v1",
				"items": [ {
					"metadata": { "name": "web-1", "namespace": "demo", "labels": { "app": "web" } },
					"spec": { "nodeName": "node-1", "containers": [
						{ "name": "full", "image": "web:1", "resources": { "requests": { "cpu": "100m", "memory": "64Mi" }, "limits": { "cpu": "1", "memory": "128Mi" } } },
						{ "name": "empty", "image": "side:1", "resources": {} },
						{ "name": "none", "image": "side:2" }
					] }
				} ]
			}
			""");

		var actual = Assert.Single(await _api.Client.ListNamespacedPodAsync("demo").ToArrayAsync());

		Assert.Equal(("demo", "web-1", "node-1"), (actual.NamespaceName, actual.PodName, actual.NodeName));
		Assert.Equal(
			[
				new PodContainer("full", "web:1", "100m", "64Mi", "1", "128Mi"),
				new PodContainer("empty", "side:1", "0", "0", "0", "0"),
				new PodContainer("none", "side:2", "0", "0", "0", "0")
			],
			actual.Containers);
	}

	[Fact]
	public async Task Node_Metrics_Are_Converted_To_Millicores_And_Mebibytes()
	{
		_api.Respond("GET /apis/metrics.k8s.io/v1beta1/nodes", 200, """
			{ "kind": "NodeMetricsList", "items": [ { "metadata": { "name": "node-1" }, "usage": { "cpu": "250m", "memory": "2Mi" } }, { "metadata": { "name": "node-2" }, "usage": {} } ] }
			""");

		var actual = await _api.Client.GetKubernetesMetricsAsync().ToArrayAsync();

		Assert.Equal([new NodeMetricsCstm("node-1", 250m, 2m), new NodeMetricsCstm("node-2", 0m, 0m)], actual);
	}

	[Theory]
	[InlineData(null, "/apis/metrics.k8s.io/v1beta1/pods")]
	[InlineData("demo", "/apis/metrics.k8s.io/v1beta1/namespaces/demo/pods")]
	public async Task Pod_Metrics_Sum_Their_Containers(string? namespaceName, string path)
	{
		_api.Respond($"GET {path}", 200, """
			{
				"kind": "PodMetricsList",
				"items": [ { "metadata": { "name": "web-1", "namespace": "demo" }, "containers": [
					{ "name": "a", "usage": { "cpu": "100m", "memory": "1Mi" } },
					{ "name": "b", "usage": { "cpu": "50m", "memory": "3Mi" } }
				] } ]
			}
			""");

		var actual = Assert.Single(await _api.Client.GetKubernetesPodsMetricsAsync(namespaceName).ToArrayAsync());

		Assert.Equal(("demo", "web-1", 150m, 4m), (actual.NamespaceName, actual.PodName, actual.UsageCPUInM, actual.UsageMemoryInMi));
		Assert.Equal([new PodMetricsContainer("a", 100m, 1m), new PodMetricsContainer("b", 50m, 3m)], actual.Containers);
	}

	[Fact]
	public async Task Replicas_Are_Written_Back_To_Deployment()
	{
		RespondWithDeployment();

		await _api.Client.SetReplaceNamespacedDeploymentReplicasAsync("demo", "web", 3);

		Assert.Equal(3, Body($"PUT {Deployment}")["spec"]!["replicas"]!.GetValue<int>());
	}

	[Fact]
	public async Task Restart_Annotates_Pod_Template_With_Current_Time()
	{
		RespondWithDeployment();
		var before = DateTimeOffset.UtcNow;

		await _api.Client.RestartReplaceNamespacedDeploymentAsync("demo", "web");

		var annotations = Body($"PUT {Deployment}")["spec"]!["template"]!["metadata"]!["annotations"]!;
		Assert.InRange(DateTimeOffset.Parse(annotations["kubectl.kubernetes.io/restartedAt"]!.GetValue<string>()), before, DateTimeOffset.UtcNow);
		Assert.Equal("kept", annotations["existing"]!.GetValue<string>());
	}

	[Theory]
	[InlineData("""{ "labels": { "app": "web" } }""")]
	[InlineData("null")]
	public async Task Restart_Works_Without_Existing_Annotations(string metadata)
	{
		_api.Respond($"GET {Deployment}", 200, $$"""
			{ "kind": "Deployment", "apiVersion": "apps/v1", "metadata": { "name": "web" }, "spec": { "selector": {}, "template": { "metadata": {{metadata}} } } }
			""");
		_api.Respond($"PUT {Deployment}", 200, "{}");

		await _api.Client.RestartReplaceNamespacedDeploymentAsync("demo", "web");

		Assert.NotNull(Body($"PUT {Deployment}")["spec"]!["template"]!["metadata"]!["annotations"]!["kubectl.kubernetes.io/restartedAt"]);
	}

	[Fact]
	public async Task ListNamespacedPod_Accepts_Partial_Container_Resources()
	{
		_api.Respond("GET /api/v1/namespaces/demo/pods", 200, """
			{
				"kind": "PodList", "apiVersion": "v1",
				"items": [ {
					"metadata": { "name": "web-1", "namespace": "demo", "labels": {} },
					"spec": { "nodeName": "node-1", "containers": [
						{ "name": "cpu", "image": "web:1", "resources": { "requests": { "cpu": "100m" }, "limits": { "cpu": "1" } } },
						{ "name": "memory", "image": "web:1", "resources": { "requests": { "memory": "64Mi" }, "limits": { "memory": "128Mi" } } }
					] }
				} ]
			}
			""");

		var actual = Assert.Single(await _api.Client.ListNamespacedPodAsync("demo").ToArrayAsync());

		Assert.Equal(
			[
				new PodContainer("cpu", "web:1", "100m", "0", "1", "0"),
				new PodContainer("memory", "web:1", "0", "64Mi", "0", "128Mi")
			],
			actual.Containers);
	}

	[Fact]
	public async Task Autoscaler_Is_Created_For_Deployment()
	{
		_api.Respond($"POST {Autoscalers}", 201, "{}");

		await _api.Client.SetReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web", 2, 5, 60, 70);

		var spec = Body($"POST {Autoscalers}")["spec"]!;
		Assert.Equal("web", spec["scaleTargetRef"]!["name"]!.GetValue<string>());
		Assert.Equal(2, spec["minReplicas"]!.GetValue<int>());
		Assert.Equal(5, spec["maxReplicas"]!.GetValue<int>());
		Assert.Equal([60, 70], spec["metrics"]!.AsArray().Select(x => x!["resource"]!["target"]!["averageUtilization"]!.GetValue<int>()));
	}

	[Fact]
	public async Task Existing_Autoscaler_Is_Replaced()
	{
		_api.Respond($"POST {Autoscalers}", 409, "{}")
			.Respond($"POST {Autoscalers}", 201, "{}")
			.Respond($"DELETE {Autoscalers}/web", 200, "{}");

		await _api.Client.SetReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web");

		Assert.Equal([$"POST {Autoscalers}", $"DELETE {Autoscalers}/web", $"POST {Autoscalers}"], _api.Requests.Select(x => x.Request));
	}

	[Fact]
	public async Task Autoscaler_Is_Deleted_When_It_Exists()
	{
		_api.Respond($"GET {Autoscalers}/web", 200, "{}")
			.Respond($"DELETE {Autoscalers}/web", 200, "{}");

		await _api.Client.DeleteReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web");

		Assert.Equal([$"GET {Autoscalers}/web", $"DELETE {Autoscalers}/web"], _api.Requests.Select(x => x.Request));
	}

	[Fact]
	public async Task Deleting_Missing_Autoscaler_Is_Ignored()
	{
		await _api.Client.DeleteReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web");

		Assert.Equal([$"GET {Autoscalers}/web"], _api.Requests.Select(x => x.Request));
	}

	private JsonNode Body(string request) => _api.Requests.Single(x => x.Request == request).Body!;

	private void RespondWithDeployment()
	{
		const string Body = """
			{
				"apiVersion": "apps/v1", "kind": "Deployment", "metadata": { "name": "web", "namespace": "demo" },
				"spec": {
					"replicas": 1, "selector": { "matchLabels": { "app": "web" } },
					"template": { "metadata": { "annotations": { "existing": "kept" } }, "spec": { "containers": [ { "name": "web", "image": "web:1" } ] } }
				}
			}
			""";
		_api.Respond($"GET {Deployment}", 200, Body).Respond($"PUT {Deployment}", 200, Body);
	}
}
