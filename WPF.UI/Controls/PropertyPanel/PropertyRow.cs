// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

using System.ComponentModel;

namespace Wpf.Ui.Controls;

/// <summary>
/// Lightweight row model displayed by the virtualized PropertyPanel.
/// </summary>
internal abstract class PropertyRow
{
}

/// <summary>
/// Row representing a single property of the selected object.
/// </summary>
internal sealed class PropertyItemRow : PropertyRow
{
    public PropertyItemRow(PropertyPanel panel, object[] owners, PropertyPanelMetadata metadata, PropertyPanelMetadata[]? metadatas)
    {
        this.Panel = panel;
        this.Owners = owners;
        this.Metadata = metadata;
        this.Metadatas = metadatas;
    }

    public PropertyPanel Panel { get; }

    /// <summary>
    /// Gets the edited objects (one for single editing).
    /// </summary>
    public object[] Owners { get; }

    public object Owner => this.Owners[0];

    /// <summary>
    /// Gets the metadata of the first object.
    /// </summary>
    public PropertyPanelMetadata Metadata { get; }

    /// <summary>
    /// Gets per-object metadata, or null when all objects share <see cref="Metadata"/>.
    /// </summary>
    public PropertyPanelMetadata[]? Metadatas { get; }
}

/// <summary>
/// Row representing a group header.
/// </summary>
internal sealed class PropertyGroupRow : PropertyRow, INotifyPropertyChanged
{
    private readonly Action<PropertyGroupRow> toggled;
    private bool isExpanded;

    public PropertyGroupRow(string groupName, bool isExpanded, Action<PropertyGroupRow> toggled)
    {
        this.GroupName = groupName;
        this.isExpanded = isExpanded;
        this.toggled = toggled;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string GroupName { get; }

    public bool IsExpanded
    {
        get => this.isExpanded;
        set
        {
            if (this.isExpanded == value)
            {
                return;
            }

            this.isExpanded = value;
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.IsExpanded)));
            this.toggled(this);
        }
    }

    public List<PropertyItemRow> Children { get; } = new();
}
