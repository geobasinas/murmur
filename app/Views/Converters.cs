using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Murmur.Core;

namespace Murmur.Views;

public sealed class ConnToBrush : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) =>
        Application.Current.FindResource(v switch
        {
            ConnState.Ok => "Ok",
            ConnState.Unauthorized or ConnState.Unreachable or ConnState.Failed => "Rec",
            _ => "TextTertiary",
        });
    public object ConvertBack(object v, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}

public sealed class BoolToVis : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) =>
        v is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) =>
        v is Visibility.Visible;
}

public sealed class InverseBoolToVis : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) =>
        v is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) =>
        v is not Visibility.Visible;
}

public sealed class CopiedToIcon : IValueConverter
{
    public static readonly CopiedToIcon Instance = new();
    public object Convert(object v, Type t, object p, CultureInfo c) =>
        Application.Current.FindResource(v is true ? "IcoCheck" : "IcoCopy");
    public object ConvertBack(object v, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}

/// <summary>Visible when value.ToString() == parameter.</summary>
public sealed class EqualsToVis : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) =>
        (v?.ToString() ?? "") == (p?.ToString() ?? "") ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}

/// <summary>Maps a value to a list index. Parameter: "v0,v1,v2". Convert: value→index, ConvertBack: index→value.</summary>
public sealed class IntIndexConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
    {
        var parts = ((string)p).Split(',');
        var s = v?.ToString() ?? "";
        for (int i = 0; i < parts.Length; i++)
            if (parts[i] == s) return i;
        return -1;
    }

    public object ConvertBack(object v, Type t, object p, CultureInfo c)
    {
        var parts = ((string)p).Split(',');
        var i = v is int n ? n : -1;
        if (i < 0 || i >= parts.Length) return Binding.DoNothing;
        if (t.IsEnum) return Enum.Parse(t, parts[i]);
        if (t == typeof(int) || t == typeof(int?)) return int.Parse(parts[i]);
        return parts[i];
    }
}
