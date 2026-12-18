namespace GameOver.Windows.IntegrationTests.Hosting;

// Sets a process environment variable and restores the previous value on dispose.
internal sealed class ProcessVariable : IDisposable
{
    private readonly string _name;
    private readonly string? _previous;

    public ProcessVariable(string name, string value)
    {
        _name = name;
        _previous = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    public void Dispose() => Environment.SetEnvironmentVariable(_name, _previous);
}
