using System;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows.Data;

namespace Wpf.Ui.Controls;

/// <summary>
/// Runtime item representing a reflected property to be edited.
/// Instances can be re-attached to another owner of the same type to be reused.
/// </summary>
public sealed class PropertyItem : INotifyPropertyChanged, IDisposable
{
    private readonly PropertyPanelMetadata _metadata;
    private object? _owner;
    private object[] _owners = Array.Empty<object>();
    private IReadOnlyList<object> _targets = Array.Empty<object>();
    private PropertyPanelMetadata[]? _metadatas;
    private readonly List<INotifyPropertyChanged> _subscribed = new();
    private IValueConverter? _converter;
    private bool _converterInitialized;
    private bool _suppressWrite;
    private bool _committing;
    private bool _hasPending;
    private object? _pending;
    private bool _isMixedValue;
    private string? _readError;
    private string? _editReason;

    /// <summary>
    /// Gets or sets the text shown when the selected objects hold different values.
    /// </summary>
    public static string MixedValueText { get; set; } = "多个值";

    public PropertyItem(object owner, PropertyInfo property, PropertyPanelAttribute attribute)
        : this(owner, PropertyMetadataCache.Get(property, attribute))
    {
    }

    internal PropertyItem(object? owner, PropertyPanelMetadata metadata)
    {
        _metadata = metadata;
        if (owner != null)
        {
            Attach(new[] { owner }, null);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal PropertyPanelMetadata Metadata => _metadata;

    public object Owner => _owner!;

    public string Name => _metadata.Name;

    public string DisplayName => _metadata.DisplayName;

    public double DisplayNameWidth => _metadata.Attribute.DisplayNameWidth;

    public string? Description => _metadata.Attribute.Description;

    public string? GroupName => _metadata.Attribute.GroupName;

    public int Order => _metadata.Attribute.Order;

    public PropertyPanelAttribute Attribute => _metadata.Attribute;

    public Type PropertyType => _metadata.PropertyType;

    public Type UnderlyingType => _metadata.UnderlyingType;

    public bool IsReadOnly => _metadata.IsReadOnly;

    public bool IsEnum => _metadata.IsEnum;

    public KeyValuePair<string, Enum>[]? EnumValues => _metadata.EnumValues;

    public double Min => _metadata.Attribute.Min;

    public double Max => _metadata.Attribute.Max;

    public double Step => _metadata.Attribute.Step;

    public PropertyFileAttribute? FileAttribute => _metadata.FileAttribute;

    public PropertyComboBoxAttribute? ComboBoxAttribute => _metadata.ComboBoxAttribute;

    /// <summary>
    /// ComboBox 下拉数据源，按 <see cref="PropertyComboBoxAttribute.ItemsSourcePath"/> 从当前编辑对象读取。
    /// </summary>
    public object? ComboBoxItemsSource => GetComboBoxItemsSource();

    /// <summary>
    /// Gets the IValueConverter instance if one is specified in the attribute.
    /// Converter is lazily instantiated and cached.
    /// </summary>
    public IValueConverter? Converter => GetConverter();

    public object? CurrentValue
    {
        get
        {
            if (_owner == null)
            {
                return null;
            }

            if (_owners.Length == 1)
            {
                return _metadata.Getter(_owner);
            }

            if (_hasPending)
            {
                return _pending;
            }

            if (_isMixedValue || _readError != null)
            {
                return null;
            }

            try
            {
                return _metadata.Getter(_owner);
            }
            catch
            {
                return null;
            }
        }

        set
        {
            if (IsReadOnly || _suppressWrite || _owner == null)
            {
                return;
            }

            if (_owners.Length > 1)
            {
                if (_editReason != null)
                {
                    return;
                }

                if (DeferCommit)
                {
                    _pending = value;
                    _hasPending = true;
                    if (_isMixedValue)
                    {
                        _isMixedValue = false;
                        NotifyMixedEditor();
                        OnPropertyChanged(nameof(Hint));
                    }

                    return;
                }

                ApplyToAll(value);
                return;
            }

            if (_metadata.Setter == null)
            {
                return;
            }

            var converted = ConvertToPropertyType(value);
            _metadata.Setter(_owner, converted);
            OnPropertyChanged(nameof(CurrentValue));
        }
    }

    /// <summary>
    /// Gets all edited objects.
    /// </summary>
    internal IReadOnlyList<object> Owners => _targets;

    /// <summary>
    /// Gets a value indicating whether several objects are edited together.
    /// </summary>
    internal bool IsMulti => _owners.Length > 1;

    /// <summary>
    /// Gets or sets a value indicating whether edits are kept pending until <see cref="CommitPending"/> (multi-object only).
    /// </summary>
    internal bool DeferCommit { get; set; }

    internal bool HasPending => _hasPending;

    /// <summary>
    /// Gets or sets the callback invoked after a multi-object commit.
    /// </summary>
    internal Action<PropertyEditCompletedEventArgs>? Completed { get; set; }

    /// <summary>
    /// Gets or sets the optional multi-object aware custom editor.
    /// </summary>
    internal IPropertyPanelMultiEditor? MultiEditor { get; set; }

    /// <summary>
    /// Gets a value indicating whether the edited objects currently hold different values.
    /// </summary>
    public bool IsMixedValue => _isMixedValue;

    /// <summary>
    /// Gets the reason why editing is not allowed for the current selection, or null.
    /// </summary>
    internal string? EditReason => _editReason;

    /// <summary>
    /// Gets the hint text (not editable reason, read error or the mixed value text), or null.
    /// </summary>
    public string? Hint => _editReason ?? _readError ?? (_isMixedValue ? MixedValueText : null);

    /// <summary>
    /// Gets the description of an enum value, or its name if no description is defined.
    /// </summary>
    public string GetEnumDescription(Enum value) => PropertyPanelMetadata.GetEnumDescription(value)!;

    /// <summary>
    /// Re-targets this item to another owner and refreshes bound editors.
    /// </summary>
    internal void Attach(object[] owners, PropertyPanelMetadata[]? metadatas)
    {
        Detach();
        _owners = owners;
        _targets = Array.AsReadOnly(owners);
        _owner = owners[0];
        _metadatas = metadatas;
        foreach (var o in owners)
        {
            if (o is INotifyPropertyChanged inpc)
            {
                inpc.PropertyChanged += OwnerOnPropertyChanged;
                _subscribed.Add(inpc);
            }
        }

        Refresh();
    }

    /// <summary>
    /// Releases the current owners without notifying editors. Pending edits are discarded; call
    /// <see cref="CommitPending"/> first to keep them.
    /// </summary>
    internal void Detach()
    {
        foreach (var inpc in _subscribed)
        {
            inpc.PropertyChanged -= OwnerOnPropertyChanged;
        }

        _subscribed.Clear();
        _owners = Array.Empty<object>();
        _targets = _owners;
        _owner = null;
        _metadatas = null;
        _hasPending = false;
        _pending = null;
        _isMixedValue = false;
        _readError = null;
        _editReason = null;
        DeferCommit = false;
        Completed = null;
        MultiEditor = null;
    }

    /// <summary>
    /// Re-reads the values of all owners and refreshes bound editors without writing back.
    /// </summary>
    internal void Refresh()
    {
        if (_owner == null)
        {
            return;
        }

        _hasPending = false;
        _pending = null;
        UpdateMixedState();

        var previous = _suppressWrite;
        _suppressWrite = true;
        try
        {
            OnPropertyChanged(nameof(CurrentValue));
            OnPropertyChanged(nameof(ComboBoxItemsSource));
            OnPropertyChanged(nameof(Hint));
        }
        finally
        {
            _suppressWrite = previous;
        }
    }

    /// <summary>
    /// Writes the pending (deferred) value to every owner.
    /// </summary>
    internal void CommitPending()
    {
        if (!_hasPending || _owner == null)
        {
            return;
        }

        var value = _pending;
        _hasPending = false;
        _pending = null;
        ApplyToAll(value);
    }

    /// <summary>
    /// Drops the pending value and shows the real values again.
    /// </summary>
    internal void DiscardPending() => Refresh();

    private PropertyPanelMetadata MetadataAt(int index) => _metadatas?[index] ?? _metadata;

    private void NotifyMixedEditor()
    {
        if (MultiEditor != null)
        {
            MultiEditor.IsMixedValue = _isMixedValue;
        }
    }

    private void UpdateMixedState()
    {
        _readError = null;
        _editReason = null;
        _isMixedValue = false;
        if (_owners.Length > 1)
        {
            try
            {
                var first = MetadataAt(0).Getter(_owners[0]);
                for (var i = 1; i < _owners.Length; i++)
                {
                    if (!Equals(first, MetadataAt(i).Getter(_owners[i])))
                    {
                        _isMixedValue = true;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                _isMixedValue = false;
                _readError = ex.GetBaseException().Message;
            }

            if (MultiEditor != null)
            {
                try
                {
                    if (!MultiEditor.CanEdit(_targets, Name, out var reason))
                    {
                        _editReason = string.IsNullOrWhiteSpace(reason) ? "当前选择不允许编辑。" : reason;
                    }
                }
                catch (Exception ex)
                {
                    _editReason = ex.GetBaseException().Message;
                }
            }
        }

        NotifyMixedEditor();
    }

    /// <summary>
    /// Writes one value to every owner. A failing owner never rolls back the others.
    /// </summary>
    private void ApplyToAll(object? value)
    {
        var owners = _owners;
        var failures = new List<PropertyEditFailure>();
        var succeeded = 0;
        _committing = true;
        try
        {
            for (var i = 0; i < owners.Length; i++)
            {
                try
                {
                    var converted = ConvertToPropertyType(value);
                    if (MultiEditor != null)
                    {
                        MultiEditor.ApplyValue(_targets, owners[i], Name, converted);
                    }
                    else
                    {
                        var setter = MetadataAt(i).Setter
                            ?? throw new InvalidOperationException($"属性 {Name} 为只读。");
                        setter(owners[i], converted);
                    }

                    succeeded++;
                }
                catch (Exception ex)
                {
                    failures.Add(new PropertyEditFailure(owners[i], Name, ex.GetBaseException()));
                }
            }
        }
        finally
        {
            _committing = false;
        }

        Refresh();
        Completed?.Invoke(new PropertyEditCompletedEventArgs(succeeded, failures.AsReadOnly()));
    }

    /// <summary>
    /// Cleans up resources and event handlers to prevent memory leaks.
    /// </summary>
    public void Dispose() => Detach();

    private object? ConvertToPropertyType(object? value)
    {
        var propertyType = _metadata.PropertyType;
        if (value == null)
        {
            return propertyType.IsValueType && Nullable.GetUnderlyingType(propertyType) == null
                ? Activator.CreateInstance(propertyType)
                : null;
        }

        var targetType = _metadata.UnderlyingType;

        if (targetType.IsEnum)
        {
            if (value is string s)
            {
                return Enum.Parse(targetType, s);
            }

            if (value.GetType().IsEnum)
            {
                return value;
            }

            return Enum.ToObject(targetType, System.Convert.ChangeType(value, Enum.GetUnderlyingType(targetType), CultureInfo.InvariantCulture)!);
        }

        if (targetType == typeof(string))
        {
            return value.ToString();
        }

        if (targetType.IsInstanceOfType(value))
        {
            return value;
        }

        try
        {
            return System.Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        }
        catch
        {
            return value;
        }
    }

    private IValueConverter? GetConverter()
    {
        if (_converterInitialized)
        {
            return _converter;
        }

        _converterInitialized = true;

        var converterType = _metadata.Attribute.Converter;
        if (converterType == null)
        {
            return null;
        }

        if (!typeof(IValueConverter).IsAssignableFrom(converterType))
        {
            System.Diagnostics.Debug.WriteLine(
                $"Warning: Converter type '{converterType.FullName}' does not implement IValueConverter");
            return null;
        }

        try
        {
            _converter = Activator.CreateInstance(converterType) as IValueConverter;
            return _converter;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Error instantiating converter '{converterType.FullName}': {ex.Message}");
            return null;
        }
    }

    private object? GetComboBoxItemsSource()
    {
        var path = ComboBoxAttribute?.ItemsSourcePath;
        if (string.IsNullOrWhiteSpace(path) || _owner == null)
        {
            return null;
        }

        return GetValueAtPath(_owner, path);
    }

    private static object? GetValueAtPath(object owner, string path)
    {
        object? current = owner;
        foreach (var segment in path.Split('.'))
        {
            if (string.IsNullOrWhiteSpace(segment) || current == null)
            {
                return null;
            }

            var property = current.GetType().GetProperty(
                segment,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property == null)
            {
                return null;
            }

            current = property.GetValue(current);
        }

        return current;
    }

    private void OwnerOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_committing)
        {
            return;
        }

        var itemsSourcePath = ComboBoxAttribute?.ItemsSourcePath;
        var itemsSourceAffected = !string.IsNullOrWhiteSpace(itemsSourcePath)
            && (string.IsNullOrEmpty(e.PropertyName)
                || string.Equals(e.PropertyName, itemsSourcePath, StringComparison.Ordinal)
                || itemsSourcePath.StartsWith(e.PropertyName + ".", StringComparison.Ordinal));

        if (!(e.PropertyName == Name || string.IsNullOrEmpty(e.PropertyName) || itemsSourceAffected))
        {
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(new Action(Refresh));
            return;
        }

        Refresh();
    }

    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
