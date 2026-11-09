// This Source Code Form is subject to the terms of the MIT License.
// If a copy of the MIT was not distributed with this file, You can obtain one at https://opensource.org/licenses/MIT.
// Copyright (C) Leszek Pomianowski and WPF UI Contributors.
// All Rights Reserved.

namespace Wpf.Ui.Gallery.ViewModels.Pages.Layout;

public partial class PropertyPanelPerformanceViewModel : ViewModel
{
    public const int PropertyCount = 1200;

    public object LargeObjectA { get; } = LargeObjectFactory.Create("ObjectA", PropertyCount);

    public object LargeObjectB { get; } = LargeObjectFactory.Create("ObjectB", PropertyCount);
}
