// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

namespace Wpf.Ui.Controls;

/// <summary>
/// Optional interface for custom editor elements (see <see cref="PropertyPanelAttribute.EditorElementType"/>)
/// that want to take part in multi-object editing.
/// </summary>
public interface IPropertyPanelMultiEditor
{
    /// <summary>
    /// Gets or sets a value indicating whether the selected objects currently hold different values.
    /// Set by the panel.
    /// </summary>
    bool IsMixedValue { get; set; }

    /// <summary>
    /// Determines whether the property can be edited for the given targets.
    /// </summary>
    bool CanEdit(IReadOnlyList<object> targets, string propertyName, out string? reason);

    /// <summary>
    /// Writes the value to one target. Called once per target; throwing marks only that target as failed.
    /// </summary>
    void ApplyValue(IReadOnlyList<object> targets, object target, string propertyName, object? value);
}
