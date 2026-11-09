// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

using System.Windows;

namespace Wpf.Ui.Controls;

/// <summary>
/// A reusable pair of PropertyItem and its editor control.
/// </summary>
internal sealed class PropertyItemView
{
    public PropertyItemView(PropertyItem item, FrameworkElement? editor)
    {
        this.Item = item;
        this.Editor = editor;
    }

    public PropertyItem Item { get; }

    public FrameworkElement? Editor { get; }
}

/// <summary>
/// Per-panel pool of PropertyItem/editor pairs keyed by property metadata.
/// </summary>
internal sealed class PropertyEditorPool
{
    private const int MaxPerKey = 16;
    private const int MaxTotal = 512;

    private readonly Dictionary<PropertyPanelMetadata, Stack<PropertyItemView>> pools = new();
    private int total;

    public int Created { get; private set; }

    public int Reused { get; private set; }

    public int Count => this.total;

    public PropertyItemView Rent(PropertyItemRow row, PropertyPanel panel)
    {
        var metadata = row.Metadata;
        if (this.pools.TryGetValue(metadata, out var stack) && stack.Count > 0)
        {
            var view = stack.Pop();
            this.total--;
            this.Reused++;
            view.Item.Attach(row.Owners, row.Metadatas);
            return view;
        }

        var item = new PropertyItem(null, metadata);
        var editor = PropertyEditorFactory.CreateEditor(item, panel);
        item.Attach(row.Owners, row.Metadatas);
        this.Created++;
        return new PropertyItemView(item, editor);
    }

    public void Return(PropertyItemView view)
    {
        view.Item.Detach();

        var metadata = view.Item.Metadata;
        if (this.total >= MaxTotal)
        {
            return;
        }

        if (!this.pools.TryGetValue(metadata, out var stack))
        {
            stack = new Stack<PropertyItemView>();
            this.pools[metadata] = stack;
        }

        if (stack.Count >= MaxPerKey)
        {
            return;
        }

        stack.Push(view);
        this.total++;
    }

    public void Clear()
    {
        this.pools.Clear();
        this.total = 0;
    }
}
