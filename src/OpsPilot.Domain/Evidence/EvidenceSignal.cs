namespace OpsPilot.Domain.Evidence;

public enum EvidenceSignal
{
    RequestRate = 0,
    ErrorRate = 1,
    Latency = 2,
    ErrorLogs = 3,
    // Only on request of the AI. The fixed collection never asks for it.
    Logs = 4,
}
