using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Panel = System.Windows.Controls.Panel;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBox = System.Windows.Controls.TextBox;
using Application = System.Windows.Application;

/// <summary>Containers named after the example names of the tests: their UI Automation class name is the type's name.</summary>
internal class ExampleSelectView : UserControl { }
internal class ExampleHeader : UserControl { }
internal class ExampleUserInfo : UserControl { }
internal class ExampleFlightView : UserControl { }
internal class ExamplePilotView : UserControl { }
internal class ExampleBookingView : UserControl { }
internal class ExampleQuestion : UserControl { }

/// <summary>
/// As <see cref="Controls"/>, in WPF, with containers: "view:Class" opens one, "end" closes it, and containers nest.
/// "link:Words" is a text that is a link. It says "ready", then "pressed &lt;name&gt;" for each press, and takes one-word orders: next, disable, enable, double,
/// state. A button is named by its text; an unnamed one is addressed by "view:Class", the container it stands in.
/// </summary>
internal static class Views
{
    private static Window? _window;
    private static string[][] _pages = [];

    private static void Say(string line)
    {
        Console.Out.WriteLine(line);
        Console.Out.Flush();
    }

    private static UserControl Container(string name) => name switch
    {
        "ExampleSelectView" => new ExampleSelectView(),
        "ExampleHeader" => new ExampleHeader(),
        "ExampleUserInfo" => new ExampleUserInfo(),
        "ExampleFlightView" => new ExampleFlightView(),
        "ExamplePilotView" => new ExamplePilotView(),
        "ExampleBookingView" => new ExampleBookingView(),
        "ExampleQuestion" => new ExampleQuestion(),
        _ => throw new ArgumentException("No container " + name),
    };

    /// <summary>"~Label" is a button with that tag and no content, so no UI Automation name at all.</summary>
    private static WpfButton Press(string name)
    {
        var label = name.TrimStart('~');
        var button = new WpfButton { Width = 150, Height = 24, Tag = label, Content = name.StartsWith('~') ? null : label };
        button.Click += (_, _) => Say("pressed " + label);
        return button;
    }

    private static Panel Build(string[] items)
    {
        var root = new StackPanel();
        var stack = new Stack<Panel>([root]);
        foreach (var item in items)
        {
            if (item == "end")
            {
                stack.Pop();
                continue;
            }
            switch (item.Split(':', 2))
            {
                case ["view", var cls]:
                    var inner = new StackPanel();
                    stack.Peek().Children.Add(WrapInContainer(cls, inner));
                    stack.Push(inner);
                    break;
                case ["button", var name]: stack.Peek().Children.Add(Press(name)); break;
                case ["list", var card]:
                    var row = new StackPanel();
                    foreach (var text in card.Split('|')) row.Children.Add(new TextBlock { Text = text });
                    stack.Peek().Children.Add(new ItemsControl { Items = { row } });
                    break;
                case ["link", var words]: stack.Peek().Children.Add(new TextBlock(new Hyperlink(new Run(words)))); break;
                case ["text", var words]: stack.Peek().Children.Add(new TextBlock { Text = words }); break;
                default: stack.Peek().Children.Add(new TextBox { Width = 150 }); break;
            }
        }
        return root;
    }

    private static UserControl WrapInContainer(string cls, Panel inner)
    {
        var view = Container(cls);
        view.Content = inner;
        return view;
    }

    private static IEnumerable<DependencyObject> Tree(DependencyObject of)
    {
        yield return of;
        foreach (var child in LogicalTreeHelper.GetChildren(of).OfType<DependencyObject>())
            foreach (var below in Tree(child)) yield return below;
    }

    private static WpfButton[] Buttons(string target) => target.StartsWith("view:", StringComparison.Ordinal)
        ? Tree(_window!).Where(e => e.GetType().Name == target[5..]).SelectMany(Tree).OfType<WpfButton>().ToArray()
        : Tree(_window!).OfType<WpfButton>().Where(b => Equals(b.Tag, target.TrimStart('~'))).ToArray();

    public static void Run(string[] items)
    {
        var at = Array.IndexOf(items, "--");
        _pages = at < 0 ? [items] : [items[..at], items[(at + 1)..]];
        _window = new Window
        {
            Title = "wayPoint test views", WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            Width = 600, Height = 400, ShowActivated = false, Content = Build(_pages[0]),
        };
        var dispatcher = Dispatcher.CurrentDispatcher;
        var started = false;
        _window.ContentRendered += (_, _) =>
        {
            // Rendered again whenever the page changes.
            if (started) return;
            started = true;
            Say("ready");
            new Thread(() =>
            {
                while (Console.In.ReadLine() is { } order) dispatcher.Invoke(() => Order(order.Split(' ', 2)));
            }) { IsBackground = true }.Start();
        };
        new Application().Run(_window);
    }

    private static void Order(string[] order)
    {
        switch (order[0])
        {
            case "next": _window!.Content = Build(_pages[1]); break;
            case "disable": foreach (var b in Buttons(order[1])) b.IsEnabled = false; break;
            case "enable": foreach (var b in Buttons(order[1])) b.IsEnabled = true; break;
            case "double": ((Panel)_window!.Content).Children.Add(Press(order[1])); break;
            case "state": Say($"state {_window!.IsVisible} {_window.Left} {_window.Top}"); return;
        }
        _window!.Dispatcher.BeginInvoke(() => Say("ok"), DispatcherPriority.ApplicationIdle);
    }
}
