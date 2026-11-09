// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

using System.Collections.Concurrent;
using System.Reflection;
using Expression = System.Linq.Expressions.Expression;

namespace Wpf.Ui.Controls;

/// <summary>
/// Immutable, cached reflection metadata of a single property.
/// </summary>
internal sealed class PropertyPanelMetadata
{
    public PropertyPanelMetadata(PropertyInfo property, PropertyPanelAttribute attribute)
    {
        this.Property = property;
        this.Attribute = attribute;
        this.Name = property.Name;
        this.DisplayName = string.IsNullOrWhiteSpace(attribute.DisplayName) ? property.Name : attribute.DisplayName!;
        this.PropertyType = property.PropertyType;
        this.UnderlyingType = Nullable.GetUnderlyingType(this.PropertyType) ?? this.PropertyType;
        this.IsReadOnly = !property.CanWrite;
        this.IsEnum = this.UnderlyingType.IsEnum;
        this.FileAttribute = property.GetCustomAttribute<PropertyFileAttribute>();
        this.ComboBoxAttribute = property.GetCustomAttribute<PropertyComboBoxAttribute>();
        this.GroupName = string.IsNullOrWhiteSpace(attribute.GroupName) ? null : attribute.GroupName;

        if (this.IsEnum)
        {
            this.EnumValues = BuildEnumValues(this.UnderlyingType);
        }

        this.Getter = CreateGetter(property);
        this.Setter = property.CanWrite ? CreateSetter(property) : null;
    }

    public PropertyInfo Property { get; }

    public PropertyPanelAttribute Attribute { get; }

    public string Name { get; }

    public string DisplayName { get; }

    public string? GroupName { get; }

    public Type PropertyType { get; }

    public Type UnderlyingType { get; }

    public bool IsReadOnly { get; }

    public bool IsEnum { get; }

    public PropertyFileAttribute? FileAttribute { get; }

    public PropertyComboBoxAttribute? ComboBoxAttribute { get; }

    public KeyValuePair<string, Enum>[]? EnumValues { get; }

    public Func<object, object?> Getter { get; }

    public Action<object, object?>? Setter { get; }

    public static string? GetEnumDescription(Enum value)
    {
        var type = value.GetType();
        var name = Enum.GetName(type, value);
        if (name == null)
        {
            return null;
        }

        var field = type.GetField(name);
        var attr = field == null
            ? null
            : System.Attribute.GetCustomAttribute(field, typeof(System.ComponentModel.DescriptionAttribute)) as System.ComponentModel.DescriptionAttribute;
        return attr == null ? name : attr.Description;
    }

    private static KeyValuePair<string, Enum>[] BuildEnumValues(Type enumType)
    {
        var enums = Enum.GetValues(enumType);
        var list = new KeyValuePair<string, Enum>[enums.Length];
        for (int i = 0; i < enums.Length; i++)
        {
            var enumValue = (Enum)enums.GetValue(i)!;
            var key = GetEnumDescription(enumValue) ?? enumValue.ToString();
            list[i] = new KeyValuePair<string, Enum>(key, enumValue);
        }

        return list;
    }

    private static Func<object, object?> CreateGetter(PropertyInfo property)
    {
        try
        {
            var getMethod = property.GetMethod;
            if (getMethod != null
                && getMethod.IsPublic
                && !getMethod.IsStatic
                && property.DeclaringType is { IsValueType: false } declaring
                && property.GetIndexParameters().Length == 0)
            {
                var param = Expression.Parameter(typeof(object), "o");
                var body = Expression.Convert(
                    Expression.Property(Expression.Convert(param, declaring), property),
                    typeof(object));
                return Expression.Lambda<Func<object, object?>>(body, param).Compile();
            }
        }
        catch
        {
            // Fall back to reflection
        }

        return o => property.GetValue(o);
    }

    private static Action<object, object?> CreateSetter(PropertyInfo property)
    {
        try
        {
            var setMethod = property.SetMethod;
            if (setMethod != null
                && setMethod.IsPublic
                && !setMethod.IsStatic
                && property.DeclaringType is { IsValueType: false } declaring
                && property.GetIndexParameters().Length == 0)
            {
                var target = Expression.Parameter(typeof(object), "o");
                var value = Expression.Parameter(typeof(object), "v");
                var body = Expression.Assign(
                    Expression.Property(Expression.Convert(target, declaring), property),
                    Expression.Convert(value, property.PropertyType));
                return Expression.Lambda<Action<object, object?>>(body, target, value).Compile();
            }
        }
        catch
        {
            // Fall back to reflection
        }

        return (o, v) => property.SetValue(o, v);
    }
}

/// <summary>
/// Cached, ordered metadata of all panel properties of one type.
/// </summary>
internal sealed class TypeMetadata
{
    private PropertyPanelMetadata[]? byDisplayName;
    private Dictionary<string, PropertyPanelMetadata>? byName;

    public TypeMetadata(PropertyPanelMetadata[] properties)
    {
        this.Properties = properties;
    }

    public PropertyPanelMetadata? Find(string name)
    {
        this.byName ??= this.Properties.ToDictionary(p => p.Name);
        return this.byName.TryGetValue(name, out var result) ? result : null;
    }

    /// <summary>
    /// Gets properties ordered by Order then Name.
    /// </summary>
    public PropertyPanelMetadata[] Properties { get; }

    /// <summary>
    /// Gets properties ordered by display name.
    /// </summary>
    public PropertyPanelMetadata[] ByDisplayName =>
        this.byDisplayName ??= this.Properties.OrderBy(p => p.DisplayName).ToArray();
}

/// <summary>
/// Global cache for reflection metadata.
/// </summary>
internal static class PropertyMetadataCache
{
    private static readonly ConcurrentDictionary<Type, TypeMetadata> TypeCache = new();
    private static readonly ConcurrentDictionary<PropertyInfo, PropertyPanelMetadata> PropertyCache = new();

    public static TypeMetadata Get(Type type)
    {
        return TypeCache.GetOrAdd(type, Build);
    }

    public static PropertyPanelMetadata Get(PropertyInfo property, PropertyPanelAttribute attribute)
    {
        var metadata = PropertyCache.GetOrAdd(property, p => new PropertyPanelMetadata(p, attribute));
        return ReferenceEquals(metadata.Attribute, attribute) ? metadata : new PropertyPanelMetadata(property, attribute);
    }

    private static TypeMetadata Build(Type type)
    {
        var list = new List<PropertyPanelMetadata>();
        foreach (var p in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (p.GetMethod == null)
            {
                continue;
            }

            var attr = p.GetCustomAttribute<PropertyPanelAttribute>(true);
            if (attr == null)
            {
                continue;
            }

            list.Add(PropertyCache.GetOrAdd(p, _ => new PropertyPanelMetadata(p, attr)));
        }

        var ordered = list
            .OrderBy(x => x.Attribute.Order)
            .ThenBy(x => x.Name)
            .ToArray();
        return new TypeMetadata(ordered);
    }
}
