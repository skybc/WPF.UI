// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

using System.Diagnostics;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using Wpf.Ui.Gallery.ControlsLookup;
using Wpf.Ui.Gallery.ViewModels.Pages.Layout;

namespace Wpf.Ui.Gallery.Views.Pages.Layout;

[GalleryPage("PropertyPanel with 1000+ properties: virtualization, caching and editor reuse.", SymbolRegular.DataUsageSettings24)]
public partial class PropertyPanelPerformancePage : INavigableView<PropertyPanelPerformanceViewModel>
{
    public PropertyPanelPerformancePage(PropertyPanelPerformanceViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = this;

        InitializeComponent();
    }

    public PropertyPanelPerformanceViewModel ViewModel { get; }

    private async void OnSelectA(object sender, RoutedEventArgs e) => await MeasureAsync("Object A", () => Select(ViewModel.LargeObjectA));

    private async void OnSelectB(object sender, RoutedEventArgs e) => await MeasureAsync("Object B", () => Select(ViewModel.LargeObjectB));

    private async void OnSelectBoth(object sender, RoutedEventArgs e) =>
        await MeasureAsync("A + B (multi-edit)", () => Select(null, new object[] { ViewModel.LargeObjectA, ViewModel.LargeObjectB }));

    private async void OnClear(object sender, RoutedEventArgs e) => await MeasureAsync("Clear", () => Select(null));

    private void Select(object? single, System.Collections.IEnumerable? many = null)
    {
        Panel.SelectedObjects = many;
        Panel.SelectedObject = single!;
    }

    private async void OnSwitch100(object sender, RoutedEventArgs e)
    {
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < 100; i++)
        {
            Select(i % 2 == 0 ? ViewModel.LargeObjectA : ViewModel.LargeObjectB);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        }

        stopwatch.Stop();
        ResultText.Text = $"100 switches: {stopwatch.ElapsedMilliseconds} ms (avg {stopwatch.ElapsedMilliseconds / 100d:F1} ms), editors created {Panel.EditorsCreated}, reused {Panel.EditorsReused}, pooled {Panel.PooledEditorCount}";
    }

    private async Task MeasureAsync(string name, Action action)
    {
        var stopwatch = Stopwatch.StartNew();
        action();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        stopwatch.Stop();
        ResultText.Text = $"{name}: {stopwatch.ElapsedMilliseconds} ms, editors created {Panel.EditorsCreated}, reused {Panel.EditorsReused}, pooled {Panel.PooledEditorCount}";
    }
}
