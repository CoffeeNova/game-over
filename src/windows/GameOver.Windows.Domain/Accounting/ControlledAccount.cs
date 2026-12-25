namespace GameOver.Windows.Domain.Accounting;

// A Windows account whose screen time is counted: one that is mapped to a child.
public sealed class ControlledAccount : AggregateRoot
{
    public ControlledAccount(string sid) => Sid = sid;

    public string Sid { get; private init; }
}
