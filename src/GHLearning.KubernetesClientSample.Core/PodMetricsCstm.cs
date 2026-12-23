namespace GHLearning.KubernetesClientSample.Core;

public record PodMetricsCstm(
	string NamespaceName,
	string PodName,
	decimal UsageCPUInM,
	decimal UsageMemoryInMi,
	IReadOnlyCollection<PodMetricsContainer> Containers);
