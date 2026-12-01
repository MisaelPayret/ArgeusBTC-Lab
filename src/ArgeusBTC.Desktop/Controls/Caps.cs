using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace ArgeusBTC.Desktop.Controls;

/// <summary>Uppercases a TextBlock's literal text; the display font lacks OpenType small caps.</summary>
public static class Caps
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");

    public static readonly DependencyProperty UpperProperty = DependencyProperty.RegisterAttached(
        "Upper", typeof(bool), typeof(Caps), new PropertyMetadata(false, OnUpperChanged));

    public static bool GetUpper(DependencyObject d) => (bool)d.GetValue(UpperProperty);

    public static void SetUpper(DependencyObject d, bool value) => d.SetValue(UpperProperty, value);

    private static void OnUpperChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb || e.NewValue is not true)
        {
            return;
        }

        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))
            .AddValueChanged(tb, (_, _) => Apply(tb));
        Apply(tb);
    }

    private static void Apply(TextBlock tb)
    {
        var upper = tb.Text.ToUpper(Spanish);
        if (upper != tb.Text)
        {
            tb.Text = upper;
        }
    }
}
