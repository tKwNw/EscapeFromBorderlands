using System;
using System.Collections.Generic;
using System.Globalization;

namespace EscapeFromBorderlands.Client;
// Shared by grenade snapshots just like the original description List. Rolls
// store values immediately; only presentation formatting waits for a reader.
internal sealed class DeferredRollText
{
    internal readonly struct Line
    {
        private readonly string _text;
        private readonly double _number;
        private readonly string? _label;
        internal readonly byte Kind;
        internal Line(string text)
        {
            _text = text;
            _number = 0;
            _label = null;
            Kind = 0;
        }

        internal Line(string format, float number)
        {
            _text = format;
            _number = number;
            _label = null;
            Kind = 1;
        }

        internal Line(string format, int number, string label)
        {
            _text = format;
            _number = number;
            _label = label;
            Kind = 2;
        }

        internal string Render(IFormatProvider provider) => Kind switch
        {
            1 => string.Format(provider, _text, (float)_number),
            2 => string.Format(provider, _text, (int)_number, _label),
            _ => _text
        };
    }

    private readonly string? _legendaryName;
    private readonly bool _legendary;
    private string? _tier;
    private NumberFormatInfo? _format;
    private List<Line>? _pending = new(5);
    private List<string>? _lines;
    internal DeferredRollText(string tierOrName, bool legendary)
    {
        _legendary = legendary;
        if (legendary)
            _legendaryName = tierOrName;
        else
            _tier = tierOrName;
    }

    internal string Tier
    {
        get
        {
            lock (this)
                return _legendary ? _tier ??= "Legendary — " + _legendaryName : _tier!;
        }
    }

    internal List<string> Lines
    {
        get
        {
            lock (this)
            {
                if (_lines is not null)
                    return _lines;
                var result = new List<string>(_pending!.Count);
                foreach (var line in _pending)
                    result.Add(line.Render(_format ?? NumberFormatInfo.InvariantInfo));
                _lines = result;
                _pending = null;
                return result;
            }
        }
    }

    internal int Count => _lines?.Count ?? _pending!.Count;

    internal void Add(string text) => Add(new Line(text));
    internal void Add(string format, float number) => Add(new Line(format, number));
    internal void Add(string format, int number, string label) => Add(new Line(format, number, label));
    private void CaptureFormat(in Line line)
    {
        if (line.Kind == 0 || _format is not null)
            return;
        var format = CultureInfo.CurrentCulture.NumberFormat;
        // Numeric text historically used the culture at roll creation, even
        // if culture/settings changed before inspecting or logging the item.
        _format = format.IsReadOnly ? format : NumberFormatInfo.ReadOnly((NumberFormatInfo)format.Clone());
    }

    private void Add(Line line)
    {
        CaptureFormat(in line);
        if (_lines is not null)
            _lines.Add(line.Render(_format ?? NumberFormatInfo.InvariantInfo));
        else
            _pending!.Add(line);
    }

    internal void Insert(int index, string text)
    {
        if (_lines is not null)
            _lines.Insert(index, text);
        else
            _pending!.Insert(index, new Line(text));
    }

    internal Line this[int index]
    {
        set
        {
            CaptureFormat(in value);
            if (_lines is not null)
                _lines[index] = value.Render(_format ?? NumberFormatInfo.InvariantInfo);
            else
                _pending![index] = value;
        }
    }
}
