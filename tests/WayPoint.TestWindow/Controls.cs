/// <summary>
/// A window with the buttons, texts and field named by the arguments, shown off the screen without taking the focus. It
/// says "pressed &lt;name&gt;" for each press and takes one-word orders on its input, answering each with one line.
/// </summary>
internal sealed class Controls : Form
{
    private readonly FlowLayoutPanel _page = new() { Dock = DockStyle.Fill };
    private readonly string[][] _pages;
    private bool _activated;

    /// <param name="items">"button:Name", "button:" (no name), "text:Words" and "field"; "--" begins the next page.</param>
    public Controls(string[] items)
    {
        Text = "wayPoint test controls";
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-20000, -20000);
        Size = new Size(600, 400);
        var at = Array.IndexOf(items, "--");
        _pages = at < 0 ? [items] : [items[..at], items[(at + 1)..]];
        Controls.Add(_page);
        Activated += (_, _) => _activated = true;
        Draw(_pages[0]);
        Shown += (_, _) =>
        {
            Say("ready");
            new Thread(Orders) { IsBackground = true }.Start();
        };
    }

    protected override bool ShowWithoutActivation => true;

    private static void Say(string line)
    {
        Console.Out.WriteLine(line);
        Console.Out.Flush();
    }

    private Button Press(string name)
    {
        var button = new Button { Text = name, Width = 150 };
        button.Click += (_, _) => Say("pressed " + name);
        return button;
    }

    private void Draw(string[] items)
    {
        _page.Controls.Clear();
        // Unnamed buttons first: one that follows a label would be given its name.
        foreach (var item in items.OrderBy(i => i == "button:" ? 0 : 1))
            _page.Controls.Add(item.Split(':', 2) switch
            {
                ["button", var name] => Press(name),
                ["text", var words] => new Label { Text = words, AutoSize = true },
                _ => new TextBox { Width = 150 },
            });
    }

    private void Orders()
    {
        while (Console.In.ReadLine() is { } order)
            Invoke(() => Order(order.Split(' ', 2)));
    }

    private void Order(string[] order)
    {
        switch (order[0])
        {
            case "next": Draw(_pages[1]); break;
            case "disable": _page.Controls.OfType<Button>().First(b => b.Text == order[1]).Enabled = false; break;
            case "double": _page.Controls.Add(Press(order[1])); break;
            case "type": _page.Controls.OfType<TextBox>().First().Text = order[1]; break;
            // Not waited for, or the order would not return while the box is open.
            case "dialog": BeginInvoke(() => new Form { StartPosition = FormStartPosition.Manual, Location = Location, ShowInTaskbar = false }.ShowDialog(this)); break;
            // As under a question whose own window is not listed.
            case "block": Enabled = false; break;
            case "hide": Hide(); break;
            case "empty" or "question" or "minimised": Planted.Show(order[0]); break;
            case "minimise": WindowState = FormWindowState.Minimized; break;
            case "state":
                Say($"state {Visible} {Location.X} {Location.Y} {_page.Controls.OfType<TextBox>().FirstOrDefault()?.Text.Length} {_activated}");
                return;
        }
        BeginInvoke(() => Say("ok"));
    }
}
