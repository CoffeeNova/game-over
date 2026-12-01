using Avalonia;
using Avalonia.Markup.Xaml;

namespace GameOver.Windows.Agent;

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
