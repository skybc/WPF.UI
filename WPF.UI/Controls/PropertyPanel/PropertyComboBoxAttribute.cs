using System;

namespace Wpf.Ui.Controls;

/// <summary>
/// Attribute for ComboBox editor configuration. Used with PropertyPanelAttribute
/// when Editor is set to ComboBox.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class PropertyComboBoxAttribute : Attribute
{
    /// <summary>
    /// 被编辑对象（PropertyPanel 当前选中对象）上的成员路径，作为 ComboBox 的 ItemsSource。
    /// 支持点分路径（如 <c>Foo.Bar</c>）。
    /// </summary>
    public string? ItemsSourcePath { get; set; }

    /// <summary>
    /// Optional DisplayMemberPath for ComboBox.
    /// Specifies which property of the items to display in the ComboBox.
    /// </summary>
    public string? DisplayMemberPath { get; set; }

    /// <summary>
    /// Optional SelectedValuePath for ComboBox.
    /// Specifies which property of the selected item to use as the value.
    /// </summary>
    public string? SelectedValuePath { get; set; }

    /// <summary>
    /// Initializes a new instance of the PropertyComboBoxAttribute class.
    /// </summary>
    public PropertyComboBoxAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the PropertyComboBoxAttribute class with ItemsSourcePath.
    /// </summary>
    /// <param name="itemsSourcePath">当前编辑对象上的成员路径，用作 ComboBox ItemsSource。</param>
    public PropertyComboBoxAttribute(string? itemsSourcePath)
    {
        ItemsSourcePath = itemsSourcePath;
    }

    /// <summary>
    /// Initializes a new instance of the PropertyComboBoxAttribute class with all parameters.
    /// </summary>
    /// <param name="itemsSourcePath">当前编辑对象上的成员路径，用作 ComboBox ItemsSource。</param>
    /// <param name="displayMemberPath">Property to display in the ComboBox.</param>
    /// <param name="selectedValuePath">Property to use as the selected value.</param>
    public PropertyComboBoxAttribute(string? itemsSourcePath, string? displayMemberPath, string? selectedValuePath)
    {
        ItemsSourcePath = itemsSourcePath;
        DisplayMemberPath = displayMemberPath;
        SelectedValuePath = selectedValuePath;
    }
}
