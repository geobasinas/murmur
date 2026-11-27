using CommunityToolkit.Mvvm.ComponentModel;

namespace Murmur.Core;

public enum ConnState { Unknown, Ok, Unauthorized, Unreachable, Failed }

public partial class ConnectionStatus : ObservableObject
{
    [ObservableProperty] public partial ConnState State { get; set; } = ConnState.Unknown;
    [ObservableProperty] public partial long LastMs { get; set; }
    [ObservableProperty] public partial DateTime? LastTestAt { get; set; }
    [ObservableProperty] public partial Usage? Usage { get; set; }

    public void Update(TestResult r)
    {
        State = r switch
        {
            TestResult.Ok => ConnState.Ok,
            TestResult.Unauthorized => ConnState.Unauthorized,
            TestResult.Unreachable => ConnState.Unreachable,
            TestResult.Failed => ConnState.Failed,
            _ => ConnState.Unknown,
        };
        LastMs = r is TestResult.Ok ok ? ok.Milliseconds : 0;
        if (r is TestResult.Ok o) Usage = o.Usage;
        LastTestAt = DateTime.Now;
    }

    public void Update(WorkerException e) => State = e.Kind switch
    {
        WorkerErrorKind.Unauthorized => ConnState.Unauthorized,
        WorkerErrorKind.Unreachable => ConnState.Unreachable,
        WorkerErrorKind.NotConfigured => ConnState.Unknown,
        _ => ConnState.Failed,
    };
}
