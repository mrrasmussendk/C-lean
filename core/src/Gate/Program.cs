using Gate.Cli;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;

try
{
    return Commands.Run(args);
}
catch (ReviewDenied failure)
{
    Surroundings.PrintError($"block C1.review {failure.Message}");
    return C6Hardening.Blocked;
}
catch (GateFailure failure)
{
    Surroundings.PrintError($"c-lean: {failure.Message}");
    return C6Hardening.GateFailed;
}
catch (Exception unexpected) when (unexpected is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or KeyNotFoundException)
{
    Surroundings.PrintError($"c-lean: stopped by {unexpected.GetType().Name}: {unexpected.Message} This is a defect in the gate or in a file it was given; nothing was passed.");
    return C6Hardening.GateFailed;
}
