using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ArgeusBTC.Desktop.ViewModels;

namespace ArgeusBTC.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        if (DataContext is MainViewModel vm)
        {
            vm.PropertyChanged += OnViewModelChanged;
        }

        StateChanged += (_, _) => SyncWindowState();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.Dashboard.Dispose();
        }

        base.OnClosed(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.Current) || !SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        if (PageHost.RenderTransform is TranslateTransform shift)
        {
            shift.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || DataContext is not MainViewModel vm)
        {
            return;
        }

        var index = e.Key - Key.D1;
        if (index >= 0 && index < vm.Items.Count)
        {
            vm.Items[index].IsSelected = true;
            e.Handled = true;
        }
    }

    private void SyncWindowState()
    {
        // A chrome-less maximized window overhangs the monitor by the resize border.
        Frame.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(1);
        Frame.BorderBrush = WindowState == WindowState.Maximized
            ? (Brush)FindResource("Bg1")
            : (Brush)FindResource("LineStrong");
        MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        MaxButton.ToolTip = WindowState == WindowState.Maximized ? "Restaurar" : "Maximizar";
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
