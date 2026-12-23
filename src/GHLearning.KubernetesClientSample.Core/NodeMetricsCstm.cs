namespace GHLearning.KubernetesClientSample.Core;

public record NodeMetricsCstm(
	string Node,
	decimal UsageCPUInM,
	decimal UsageMemoryInMi);
