using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ArgeusBTC.Desktop.ViewModels;

namespace ArgeusBTC.Desktop.Views;

public partial class DashboardView : UserControl
{
    public DashboardView() => InitializeComponent();
}

public partial class PoolView : UserControl
{
    public PoolView() => InitializeComponent();

    // PasswordBox.Password is not bindable by design; forward it explicitly.
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is PoolViewModel vm)
        {
            vm.Password = Secret.Password;
        }
    }
}

public partial class LabView : UserControl
{
    public LabView() => InitializeComponent();
}

public partial class SafetyView : UserControl
{
    public SafetyView() => InitializeComponent();
}

public partial class EconomicsView : UserControl
{
    public EconomicsView() => InitializeComponent();
}

public partial class LogView : UserControl
{
    public LogView() => InitializeComponent();
}

public partial class TerminalView : UserControl
{
    private ScrollViewer? _scroll;
    private TerminalViewModel? _vm;
    private bool _autoScrolling;

    public TerminalView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Feed.ApplyTemplate();
            _scroll = Feed.Template.FindName("Scroll", Feed) as ScrollViewer;
            if (_scroll is not null)
            {
                _scroll.ScrollChanged += OnScrollChanged;
            }

            Attach(DataContext as TerminalViewModel);
            ScrollToEnd();
        };
        Unloaded += (_, _) => Attach(null);
        DataContextChanged += (_, e) => Attach(e.NewValue as TerminalViewModel);
    }

    private void Attach(TerminalViewModel? vm)
    {
        if (_vm?.Lines is INotifyCollectionChanged old)
        {
            old.CollectionChanged -= OnLines;
        }

        _vm = vm;
        if (_vm?.Lines is INotifyCollectionChanged now)
        {
            now.CollectionChanged += OnLines;
        }
    }

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_vm?.Follow == true)
        {
            Dispatcher.BeginInvoke(ScrollToEnd, DispatcherPriority.Background);
        }
    }

    private void ScrollToEnd()
    {
        if (_scroll is null)
        {
            return;
        }

        _autoScrolling = true;
        _scroll.ScrollToEnd();
    }

    // Reading back pauses follow; returning to the bottom resumes it.
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_vm is null || _scroll is null)
        {
            return;
        }

        if (_autoScrolling)
        {
            if (e.ExtentHeightChange == 0)
            {
                _autoScrolling = false;
            }

            return;
        }

        if (e.VerticalChange != 0 && e.ExtentHeightChange == 0)
        {
            _vm.Follow = _scroll.VerticalOffset >= _scroll.ScrollableHeight - 2;
        }
    }
}

public partial class EarningsView : UserControl
{
    public EarningsView() => InitializeComponent();
}

public partial class AboutView : UserControl
{
    public AboutView() => InitializeComponent();
}
