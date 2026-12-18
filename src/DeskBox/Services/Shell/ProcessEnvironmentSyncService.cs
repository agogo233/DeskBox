using System.ComponentModel;
using System.Diagnostics;
using DeskBox.Platform;

namespace DeskBox.Services;

internal static class ProcessEnvironmentSyncService
{
    private static readonly LaunchEnvironmentCache Cache = new(
        WindowsUserEnvironment.Read,
        LaunchEnvironment.InheritedFallback,
        static message => App.Log($"[EnvSync] {message}"));

    internal static void WarmUp() => _ = Cache.EnsureStarted();
    internal static void ScheduleRefreshFromSettingChange() => Cache.Invalidate();

    // Synchronous Shell calls run on the bounded STA launch workers. Async callers
    // can also await readiness before dispatching work to a worker.
    internal static LaunchEnvironment Current => Cache.GetAsync().GetAwaiter().GetResult();
    internal static Task<LaunchEnvironment> GetAsync() => Cache.GetAsync();
    internal static void Apply(ProcessStartInfo start) => Current.Apply(start);

    // Child-launch contamination scrub (local fork hardening): ELECTRON_RUN_AS_NODE=1
    // or __COMPAT_LAYER leaked from a developer host would break or downgrade the
    // launched default handler. Reference-counted so concurrent STA launches never
    // restore a variable while a sibling launch is still in flight.
    private static readonly string[] s_childLaunchImmediateScrubNames =
    [
        "ELECTRON_RUN_AS_NODE",
        "__COMPAT_LAYER"
    ];

    private static readonly object ChildLaunchGate = new();
    private static int s_activeChildLaunchScopes;
    private static Dictionary<string, string>? s_savedChildLaunchVariables;

    internal static IDisposable? AcquireChildLaunchContaminationScope()
    {
        lock (ChildLaunchGate)
        {
            if (s_activeChildLaunchScopes == 0)
            {
                Dictionary<string, string>? saved = null;
                foreach (string name in s_childLaunchImmediateScrubNames)
                {
                    string? current = Environment.GetEnvironmentVariable(name);
                    if (current is null)
                    {
                        continue;
                    }

                    saved ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    saved[name] = current;
                    Environment.SetEnvironmentVariable(name, null);
                }

                if (saved is null)
                {
                    return null;
                }

                s_savedChildLaunchVariables = saved;
            }
            else if (s_savedChildLaunchVariables is null)
            {
                return null;
            }

            s_activeChildLaunchScopes++;
            return new ChildLaunchContaminationReleaseScope();
        }
    }

    private sealed class ChildLaunchContaminationReleaseScope : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            lock (ChildLaunchGate)
            {
                if (s_activeChildLaunchScopes > 0)
                {
                    s_activeChildLaunchScopes--;
                }

                if (s_activeChildLaunchScopes == 0 && s_savedChildLaunchVariables is not null)
                {
                    foreach ((string name, string value) in s_savedChildLaunchVariables)
                    {
                        Environment.SetEnvironmentVariable(name, value);
                    }

                    s_savedChildLaunchVariables = null;
                }
            }
        }
    }
}

/// <summary>A single reader builds complete generations off the UI thread. Never hold
/// the gate across userenv, process creation, COM, or a wait for a modal dialog.</summary>
internal sealed class LaunchEnvironmentCache(
    Func<Dictionary<string, string>> read,
    Func<LaunchEnvironment> fallback,
    Action<string> log,
    int waitMs = 1500,
    int debounceMs = 300,
    int retryMs = 5000)
{
    private readonly object _gate = new();
    private readonly Lazy<LaunchEnvironment> _fallback = new(fallback);
    private LaunchEnvironment? _snapshot;
    private Task? _reader;
    private long _requested;
    private long _retryAt;
    private bool _retry;

    internal Task EnsureStarted()
    {
        lock (_gate)
        {
            if (_reader is not null) return _reader;
            if (_retry ? Environment.TickCount64 < _retryAt : _snapshot is not null)
                return Task.CompletedTask;

            return _reader = Task.Run(ReadLatestAsync);
        }
    }

    internal void Invalidate()
    {
        lock (_gate)
        {
            _requested++;
            _reader ??= Task.Run(ReadLatestAsync);
        }
    }

    internal async Task<LaunchEnvironment> GetAsync()
    {
        Task pending = EnsureStarted();
        try
        {
            await pending.WaitAsync(TimeSpan.FromMilliseconds(waitMs)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Do not cancel the shared native read. It can still recover after logon.
        }

        return Volatile.Read(ref _snapshot) ?? _fallback.Value;
    }

    private async Task ReadLatestAsync()
    {
        while (true)
        {
            long request;
            lock (_gate) request = _requested;
            if (request != 0)
            {
                await Task.Delay(debounceMs).ConfigureAwait(false);
                lock (_gate)
                    if (request != _requested) continue;
            }

            LaunchEnvironment? next = null;
            string? diagnostic = null;
            try
            {
                var variables = read();
                // A successful API call without the user's loaded profile is not
                // sufficient. Never publish a system-only or partial replacement.
                foreach (string name in new[] { "SystemRoot", "USERPROFILE", "Path" })
                    if (!variables.TryGetValue(name, out string? value) || string.IsNullOrWhiteSpace(value))
                        throw new InvalidDataException();

                var previous = Volatile.Read(ref _snapshot);
                next = previous?.Matches(variables) == true
                    ? previous : new LaunchEnvironment(variables, (previous?.Version ?? 0) + 1);
                if (next != previous)
                    diagnostic = $"Ready version={next.Version} count={next.Variables.Count}";
            }
            catch (Exception ex)
            {
                // Never log environment values, process arguments or exception messages.
                int code = ex is Win32Exception native ? native.NativeErrorCode : ex.HResult;
                diagnostic = $"Refresh failed type={ex.GetType().Name} code={code}";
            }

            lock (_gate)
            {
                if (request != _requested) continue;
                if (next is not null) Volatile.Write(ref _snapshot, next);
                _retry = next is null;
                _retryAt = Environment.TickCount64 + retryMs;
                _reader = null;
            }

            if (diagnostic is not null)
            {
                try { log(diagnostic); }
                catch { /* Logging must not block launches during shutdown. */ }
            }
            return;
        }
    }
}
