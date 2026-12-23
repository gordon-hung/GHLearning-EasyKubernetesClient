using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GHLearning.KubernetesClientSample.Core;
using GHLearning.KubernetesClientSample.WebApi.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GHLearning.KubernetesClientSample.WebApiTests;

public sealed class WebApiTests : IDisposable
{
	/// <summary>
	/// Hosts the real startup pipeline in memory. The Kubernetes client is a substitute, so no kubeconfig is read and no
	/// cluster is contacted.
	/// </summary>
	private sealed class IsolatedAppFactory(IKubernetesClient client, string environment = "Development") : WebApplicationFactory<KubernetesController>
	{
		protected override void ConfigureWebHost(IWebHostBuilder builder)
			=> builder
				.UseEnvironment(environment)
				.UseSetting("Kubernetes:KubeconfigPath", string.Empty)
				.UseSetting("Kubernetes:CurrentContext", string.Empty)
				.ConfigureTestServices(services => services.AddSingleton(client));
	}

	private readonly IKubernetesClient _kubernetes = Substitute.For<IKubernetesClient>();
	private readonly IsolatedAppFactory _factory;
	private readonly HttpClient _client;

	public WebApiTests()
	{
		_factory = new(_kubernetes);
		_client = _factory.CreateClient();
	}

	public void Dispose()
	{
		_client.Dispose();
		_factory.Dispose();
	}

	[Fact]
	public async Task Namespaces_Are_Listed()
	{
		_kubernetes.ListNamespaceAsync(Arg.Any<CancellationToken>()).Returns(Stream(new NamespaceCstm("demo", "Active", new Dictionary<string, string>())));

		Assert.Equal("demo", (await GetSingleAsync("/api/k8s")).GetProperty("name").GetString());
	}

	[Fact]
	public async Task Pods_Of_Namespace_Are_Listed()
	{
		_kubernetes.ListNamespacedPodAsync("demo", Arg.Any<CancellationToken>()).Returns(Stream(new PodDeploy("demo", "web-1", "node-1", new Dictionary<string, string>(), [])));

		Assert.Equal("web-1", (await GetSingleAsync("/api/k8s/demo")).GetProperty("podName").GetString());
	}

	[Fact]
	public async Task Node_Metrics_Are_Listed()
	{
		_kubernetes.GetKubernetesMetricsAsync(Arg.Any<CancellationToken>()).Returns(Stream(new NodeMetricsCstm("node-1", 1m, 2m)));

		Assert.Equal("node-1", (await GetSingleAsync("/api/k8s/nodes/metrics")).GetProperty("node").GetString());
	}

	[Theory]
	[InlineData("", null)]
	[InlineData("?namespaceName=demo", "demo")]
	public async Task Pod_Metrics_Are_Listed(string query, string? namespaceName)
	{
		_kubernetes.GetKubernetesPodsMetricsAsync(namespaceName, Arg.Any<CancellationToken>()).Returns(Stream(new PodMetricsCstm("demo", "web-1", 1m, 2m, [])));

		Assert.Equal("web-1", (await GetSingleAsync($"/api/k8s/pods/metrics{query}")).GetProperty("podName").GetString());
	}

	[Fact]
	public async Task Replicas_Are_Passed_To_Client()
	{
		using var response = await _client.PatchAsJsonAsync("/api/k8s/demo/web/replicas", 3);

		response.EnsureSuccessStatusCode();
		await _kubernetes.Received(1).SetReplaceNamespacedDeploymentReplicasAsync("demo", "web", 3, Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Restart_Is_Passed_To_Client()
	{
		using var content = JsonContent.Create(new { });
		using var response = await _client.PostAsync("/api/k8s/demo/web/restart", content);

		response.EnsureSuccessStatusCode();
		await _kubernetes.Received(1).RestartReplaceNamespacedDeploymentAsync("demo", "web", Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Autoscaler_Settings_Are_Passed_To_Client()
	{
		_kubernetes.SetReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web", 2, 5, 60, 70, Arg.Any<CancellationToken>()).Returns(new { name = "web" });

		using var response = await _client.PatchAsJsonAsync("/api/k8s/demo/web/horizontalpodautoscaler", new { MinReplicas = 2, MaxReplicas = 5, CpuAverageUtilization = 60, MemoryAverageUtilization = 70 });

		Assert.Equal("web", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
	}

	[Fact]
	public async Task Autoscaler_Deletion_Is_Passed_To_Client()
	{
		using var response = await _client.DeleteAsync("/api/k8s/demo/web/horizontalpodautoscaler");

		response.EnsureSuccessStatusCode();
		await _kubernetes.Received(1).DeleteReplaceNamespacedDeploymentHorizontalPodAutoscalerAsync("demo", "web", Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Missing_Kubernetes_Settings_Fall_Back_To_Defaults()
	{
		var kubernetes = (await _client.GetFromJsonAsync<JsonElement>("/api/info")).GetProperty("kubernetes");

		Assert.Equal("default", kubernetes.GetProperty("currentContext").GetString());
		Assert.EndsWith("config", kubernetes.GetProperty("kubeconfigPath").GetString());
	}

	[Theory]
	[InlineData("Development", "/live", HttpStatusCode.OK)]
	[InlineData("Development", "/healthz", HttpStatusCode.OK)]
	[InlineData("Development", "/openapi/v1.json", HttpStatusCode.OK)]
	[InlineData("Production", "/openapi/v1.json", HttpStatusCode.NotFound)]
	public async Task Endpoint_Responds(string environment, string path, HttpStatusCode expected)
	{
		using var factory = new IsolatedAppFactory(_kubernetes, environment);
		using var client = factory.CreateClient();

		using var response = await client.GetAsync(path);

		Assert.Equal(expected, response.StatusCode);
	}

	private static IAsyncEnumerable<T> Stream<T>(T item) => new[] { item }.ToAsyncEnumerable();

	private async Task<JsonElement> GetSingleAsync(string path)
		=> Assert.Single((await _client.GetFromJsonAsync<JsonElement[]>(path).ConfigureAwait(true))!);
}
