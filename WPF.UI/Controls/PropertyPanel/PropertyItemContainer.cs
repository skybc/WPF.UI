// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

namespace Wpf.Ui.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

/// <summary>
/// Recyclable row container. The PropertyItem and editor are rented from the panel pool when a row is assigned and returned when released.
/// Layout switches between inline and stacked modes when recycled.
/// </summary>
internal sealed class PropertyItemContainer : Grid
{
    private readonly TextBlock label;
    private readonly TextBlock hint;
    private readonly ColumnDefinition labelColumn;
    private PropertyItemRow? row;
    private PropertyItemView? view;

    public PropertyItemContainer()
    {
        this.VerticalAlignment = VerticalAlignment.Top;
        this.Margin = new Thickness(0, 4, 0, 4);

        this.labelColumn = new ColumnDefinition { Width = new GridLength(PropertyPanel.DefaultDisplayNameWidth) };
        this.ColumnDefinitions.Add(this.labelColumn);
        this.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        this.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        this.label = new TextBlock { Margin = new Thickness(0, 0, 4, 0) };
        SetColumn(this.label, 0);
        this.Children.Add(this.label);

        this.hint = new TextBlock
        {
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = Visibility.Collapsed,
        };
        this.hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        SetColumn(this.hint, 2);
        System.Windows.Controls.Panel.SetZIndex(this.hint, 1);
        this.Children.Add(this.hint);

        this.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        this.Loaded += this.OnLoaded;
        this.Unloaded += this.OnUnloaded;
        this.DataContextChanged += this.OnDataContextChanged;
        this.AddHandler(LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(this.OnLostKeyboardFocus));
        this.PreviewKeyDown += this.OnPreviewKeyDown;
    }

    private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (this.view is { Item.HasPending: true } && !(e.NewFocus is DependencyObject target && this.IsAncestorOf(target)))
        {
            this.view.Item.CommitPending();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (this.view is not { Item.IsMulti: true, Item.DeferCommit: true } || e.OriginalSource is not System.Windows.Controls.TextBox box)
        {
            return;
        }

        if (e.Key == Key.Enter && !box.AcceptsReturn)
        {
            this.view.Item.CommitPending();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            this.view.Item.DiscardPending();
            e.Handled = true;
        }
    }

    private void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PropertyItem.Hint))
        {
            this.UpdateHint();
        }
    }

    private void UpdateHint()
    {
        var current = this.view;
        if (current == null)
        {
            return;
        }

        var text = current.Item.Hint;
        this.hint.Text = text;
        this.hint.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        if (current.Editor != null)
        {
            current.Editor.IsEnabled = !current.Item.IsReadOnly && current.Item.EditReason == null;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        this.Release();
        this.row = e.NewValue as PropertyItemRow;
        if (this.row != null && this.IsLoaded)
        {
            this.Acquire();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (this.view == null)
        {
            this.row ??= this.DataContext as PropertyItemRow;
            if (this.row != null)
            {
                this.Acquire();
            }
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        this.Release();
    }

    private void Acquire()
    {
        var current = this.row;
        if (current == null || this.view != null)
        {
            return;
        }

        var panel = current.Panel;
        var metadata = current.Metadata;
        var attribute = metadata.Attribute;
        var stacked = attribute.DisplayNameOnSeparateLine;
        var labelWidth = attribute.DisplayNameWidth > 0 ? attribute.DisplayNameWidth : panel.DisplayNameWidth;

        this.ApplyLayout(stacked, labelWidth);
        this.label.Text = metadata.DisplayName;
        this.label.VerticalAlignment = panel.DisplayNameVerticalAlignment;
        this.label.HorizontalAlignment = stacked ? HorizontalAlignment.Left : panel.DisplayNameHorizontalAlignment;

        this.view = panel.EditorPool.Rent(current, panel);

        var item = this.view.Item;
        var editor = this.view.Editor;
        if (current.Owners.Length > 1)
        {
            item.Completed = panel.RaiseEditCompleted;
            item.DeferCommit = editor is System.Windows.Controls.TextBox;
            if (editor is IPropertyPanelMultiEditor multiEditor)
            {
                item.MultiEditor = multiEditor;
                item.Refresh();
            }
        }

        item.PropertyChanged += this.OnItemPropertyChanged;
        this.hint.Margin = editor is System.Windows.Controls.CheckBox ? new Thickness(24, 0, 0, 0) : new Thickness(8, 0, 8, 0);
        if (editor != null)
        {
            editor.VerticalAlignment = VerticalAlignment.Center;
            editor.HorizontalAlignment = HorizontalAlignment.Stretch;
            this.Children.Add(editor);
            this.PositionEditor(editor, stacked);
        }

        this.UpdateHint();

        if (!string.IsNullOrEmpty(attribute.IsVisible))
        {
            this.SetBinding(VisibilityProperty, new Binding(attribute.IsVisible)
            {
                Source = current.Owner,
                Mode = BindingMode.OneWay,
                Converter = new BooleanToVisibilityConverter(),
            });
        }
    }

    private void Release()
    {
        var current = this.view;
        if (current != null)
        {
            this.view = null;
            current.Item.PropertyChanged -= this.OnItemPropertyChanged;
            current.Item.CommitPending();
            this.hint.Visibility = Visibility.Collapsed;
            if (current.Editor != null)
            {
                this.Children.Remove(current.Editor);
                current.Editor.IsEnabled = !current.Item.IsReadOnly;
            }

            this.row?.Panel.EditorPool.Return(current);
        }

        if (this.row != null && !string.IsNullOrEmpty(this.row.Metadata.Attribute.IsVisible))
        {
            BindingOperations.ClearBinding(this, VisibilityProperty);
            this.Visibility = Visibility.Visible;
        }

        this.ApplyLayout(stacked: false, PropertyPanel.DefaultDisplayNameWidth);
    }

    /// <summary>
    /// 在行内 / 堆叠布局间切换；虚拟化回收时须在 Release 中恢复行内布局。
    /// </summary>
    private void ApplyLayout(bool stacked, double labelWidth)
    {
        this.RowDefinitions.Clear();
        this.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (stacked)
        {
            this.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            this.labelColumn.Width = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            this.labelColumn.Width = new GridLength(labelWidth);
        }

        if (stacked)
        {
            SetRow(this.label, 0);
            SetColumn(this.label, 0);
            SetColumnSpan(this.label, 3);
            SetRow(this.hint, 1);
            SetColumn(this.hint, 0);
            SetColumnSpan(this.hint, 3);
        }
        else
        {
            SetRow(this.label, 0);
            SetColumn(this.label, 0);
            SetColumnSpan(this.label, 1);
            SetRow(this.hint, 0);
            SetColumn(this.hint, 2);
            SetColumnSpan(this.hint, 1);
        }
    }

    private void PositionEditor(UIElement editor, bool stacked)
    {
        if (stacked)
        {
            SetRow(editor, 1);
            SetColumn(editor, 0);
            SetColumnSpan(editor, 3);
        }
        else
        {
            SetRow(editor, 0);
            SetColumn(editor, 2);
            SetColumnSpan(editor, 1);
        }
    }
}
