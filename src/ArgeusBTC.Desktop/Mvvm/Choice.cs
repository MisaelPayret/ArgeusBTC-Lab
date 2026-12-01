namespace ArgeusBTC.Desktop.Mvvm;

/// <summary>One option of a single-select group rendered as segmented radio buttons.</summary>
public sealed class Choice<T> : ObservableObject
{
    private readonly Action<T> _onSelected;
    private bool _isSelected;

    public Choice(T value, string label, Action<T> onSelected, string detail = "", bool isEnabled = true)
    {
        Value = value;
        Label = label;
        Detail = detail;
        IsEnabled = isEnabled;
        _onSelected = onSelected;
    }

    public T Value { get; }

    public string Label { get; }

    public string Detail { get; }

    public bool IsEnabled { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value) && value)
            {
                _onSelected(Value);
            }
        }
    }

    public static IReadOnlyList<Choice<T>> Group(IEnumerable<(T Value, string Label, string Detail, bool Enabled)> items, T initial, Action<T> onSelected)
    {
        List<Choice<T>> list = [];
        foreach (var (value, label, detail, enabled) in items)
        {
            list.Add(new Choice<T>(value, label, v =>
            {
                foreach (var other in list)
                {
                    if (!EqualityComparer<T>.Default.Equals(other.Value, v))
                    {
                        other.IsSelected = false;
                    }
                }

                onSelected(v);
            }, detail, enabled));
        }

        var first = list.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, initial));
        if (first is not null)
        {
            first.IsSelected = true;
        }

        return list;
    }

    public static IReadOnlyList<Choice<T>> Group(IEnumerable<T> values, Func<T, string> label, T initial, Action<T> onSelected) =>
        Group(values.Select(v => (v, label(v), string.Empty, true)), initial, onSelected);
}
