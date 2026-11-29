using System.ComponentModel;
using System.Windows;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

public partial class ProgressDialog : Window
{
    private readonly CancellationTokenSource _cts = new();
    private bool _finished;

    public ProgressDialog(string title)
    {
        InitializeComponent();
        Title = title;
    }

    public CancellationToken Token => _cts.Token;

    public void Report(OpProgress p)
    {
        CurrentText.Text = p.CurrentItem;
        Bar.Value = p.Fraction;
        PercentText.Text = $"{p.Fraction:P0}";
    }

    public void Finish()
    {
        _finished = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        CurrentText.Text = "Cancelling...";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            _cts.Cancel();
            e.Cancel = true; // closes once the worker has stopped
        }
        base.OnClosing(e);
    }
}
