namespace Gate.Model;

internal sealed record BehaviorCase(string Operation, string Input, string Expected);

internal sealed record ContractRunner(string Name, string Command);

internal sealed record ContractSuite(IReadOnlyList<ContractRunner> Implementations, double TimeoutSeconds);
