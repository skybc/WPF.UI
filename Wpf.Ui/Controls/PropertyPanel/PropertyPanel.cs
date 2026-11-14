using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Wpf.Ui.Controls;

/// <summary>
/// Enum for sort mode.
/// </summary>
public enum PropertySortMode
{
    /// <summary>
    /// Sort by category (group).
    /// </summary>
    Category = 0,

    /// <summary>
    /// Sort by name (flat list).
    /// </summary>
    Name = 1,
}

/// <summary>
/// A dynamic property grid-like panel that generates editors based on attributes and types.
/// Rows are virtualized and recycled; reflection metadata and editors are cached and reused.
/// </summary>
public class PropertyPanel : ItemsControl
{
    /// <summary>
    /// Dependency property for SelectedObject.
    /// </summary>
    public static readonly DependencyProperty SelectedObjectProperty = DependencyProperty.Register(
        nameof(SelectedObject),
        typeof(object),
        typeof(PropertyPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnRefreshPropertyChanged));

    /// <summary>
    /// Dependency property for SelectedObjects. When it yields at least one object it takes precedence over SelectedObject.
    /// </summary>
    public static readonly DependencyProperty SelectedObjectsProperty = DependencyProperty.Register(
        nameof(SelectedObjects),
        typeof(System.Collections.IEnumerable),
        typeof(PropertyPanel),
        new PropertyMetadata(null, OnRefreshPropertyChanged));

    /// <summary>
    /// 属性 DisplayName（标题）列默认宽度，与 <see cref="DisplayNameWidthProperty"/> 默认值一致。
    /// </summary>
    internal const double DefaultDisplayNameWidth = 80d;

    /// <summary>
    /// Dependency property for DisplayNameWidth.
    /// </summary>
    public static readonly DependencyProperty DisplayNameWidthProperty = DependencyProperty.Register(
        nameof(DisplayNameWidth),
        typeof(double),
        typeof(PropertyPanel),
        new PropertyMetadata(DefaultDisplayNameWidth, OnRefreshPropertyChanged));

    /// <summary>
    /// Dependency property for DisplayNameHorizontalAlignment.
    /// </summary>
    public static readonly DependencyProperty DisplayNameHorizontalAlignmentProperty = DependencyProperty.Register(
        nameof(DisplayNameHorizontalAlignment),
        typeof(HorizontalAlignment),
        typeof(PropertyPanel),
        new PropertyMetadata(HorizontalAlignment.Right, OnRefreshPropertyChanged));

    /// <summary>
    /// Dependency property for DisplayNameVerticalAlignment.
    /// </summary>
    public static readonly DependencyProperty DisplayNameVerticalAlignmentProperty = DependencyProperty.Register(
        nameof(DisplayNameVerticalAlignment),
        typeof(VerticalAlignment),
        typeof(PropertyPanel),
        new PropertyMetadata(VerticalAlignment.Center, OnRefreshPropertyChanged));

    /// <summary>
    /// Dependency property for SortMode.
    /// </summary>
    public static readonly DependencyProperty SortModeProperty = DependencyProperty.Register(
        nameof(SortMode),
        typeof(PropertySortMode),
        typeof(PropertyPanel),
        new PropertyMetadata(PropertySortMode.Category, OnSortModeChanged));

    /// <summary>
    /// Dependency property for SearchText.
    /// </summary>
    public static readonly DependencyProperty SearchTextProperty = DependencyProperty.Register(
        nameof(SearchText),
        typeof(string),
        typeof(PropertyPanel),
        new PropertyMetadata(string.Empty, OnSearchTextChanged));

    /// <summary>
    /// Dependency property for ShowSortByCategoryButton.
    /// </summary>
    public static readonly DependencyProperty ShowSortByCategoryButtonProperty = DependencyProperty.Register(
        nameof(ShowSortByCategoryButton),
        typeof(bool),
        typeof(PropertyPanel),
        new PropertyMetadata(true, OnSortButtonOptionsChanged));

    /// <summary>
    /// Dependency property for ShowSortByNameButton.
    /// </summary>
    public static readonly DependencyProperty ShowSortByNameButtonProperty = DependencyProperty.Register(
        nameof(ShowSortByNameButton),
        typeof(bool),
        typeof(PropertyPanel),
        new PropertyMetadata(true, OnSortButtonOptionsChanged));

    /// <summary>
    /// Dependency property for ShowSearchBox.
    /// </summary>
    public static readonly DependencyProperty ShowSearchBoxProperty = DependencyProperty.Register(
        nameof(ShowSearchBox),
        typeof(bool),
        typeof(PropertyPanel),
        new PropertyMetadata(true));

    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(150);

    private readonly RowCollection rows = new();
    private readonly HashSet<string> collapsedGroups = new();
    private readonly PropertyEditorPool editorPool = new();
    private DispatcherTimer? searchTimer;
    private bool refreshPending;
    private ToggleButton? sortCategoryButton;
    private ToggleButton? sortNameButton;

    /// <summary>
    /// Initializes static members of the PropertyPanel class.
    /// </summary>
    static PropertyPanel()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(PropertyPanel),
            new FrameworkPropertyMetadata(typeof(PropertyPanel)));
    }

    /// <summary>
    /// Initializes a new instance of the PropertyPanel class.
    /// </summary>
    public PropertyPanel()
    {
        this.ItemsSource = this.rows;
        this.Unloaded += this.OnUnloaded;
    }

    /// <summary>
    /// Gets or sets the selected object for property editing.
    /// </summary>
    public object SelectedObject
    {
        get => this.GetValue(SelectedObjectProperty);
        set => this.SetValue(SelectedObjectProperty, value);
    }

    /// <summary>
    /// Gets or sets the objects edited together. Only properties shared by all objects (same name, type,
    /// display name and editor configuration, and writable) are shown. Duplicates and nulls are ignored.
    /// </summary>
    public System.Collections.IEnumerable? SelectedObjects
    {
        get => (System.Collections.IEnumerable?)this.GetValue(SelectedObjectsProperty);
        set => this.SetValue(SelectedObjectsProperty, value);
    }

    /// <summary>
    /// Occurs after a multi-object edit has been written. Failures do not roll back successful targets.
    /// </summary>
    public event EventHandler<PropertyEditCompletedEventArgs>? EditCompleted;

    /// <summary>
    /// Gets the number of editors created (not reused from the pool).
    /// </summary>
    public int EditorsCreated => this.editorPool.Created;

    /// <summary>
    /// Gets the number of times an editor was reused from the pool.
    /// </summary>
    public int EditorsReused => this.editorPool.Reused;

    /// <summary>
    /// Gets the number of editors currently waiting in the pool.
    /// </summary>
    public int PooledEditorCount => this.editorPool.Count;

    /// <summary>
    /// 获取或设置属性 DisplayName（标题）列默认宽度；当 <see cref="PropertyPanelAttribute.DisplayNameWidth"/> 为 0 时行容器继承此值。默认 80。
    /// </summary>
    public double DisplayNameWidth
    {
        get => (double)this.GetValue(DisplayNameWidthProperty);
        set => this.SetValue(DisplayNameWidthProperty, value);
    }

    /// <summary>
    /// Gets or sets the horizontal alignment of the DisplayName label.
    /// </summary>
    public HorizontalAlignment DisplayNameHorizontalAlignment
    {
        get => (HorizontalAlignment)this.GetValue(DisplayNameHorizontalAlignmentProperty);
        set => this.SetValue(DisplayNameHorizontalAlignmentProperty, value);
    }

    /// <summary>
    /// Gets or sets the vertical alignment of the DisplayName label.
    /// </summary>
    public VerticalAlignment DisplayNameVerticalAlignment
    {
        get => (VerticalAlignment)this.GetValue(DisplayNameVerticalAlignmentProperty);
        set => this.SetValue(DisplayNameVerticalAlignmentProperty, value);
    }

    /// <summary>
    /// Gets or sets the sort mode (Category or Name). Default is Category.
    /// </summary>
    public PropertySortMode SortMode
    {
        get => (PropertySortMode)this.GetValue(SortModeProperty);
        set => this.SetValue(SortModeProperty, value);
    }

    /// <summary>
    /// Gets or sets the search text for filtering properties. Default is empty.
    /// </summary>
    public string SearchText
    {
        get => (string)this.GetValue(SearchTextProperty);
        set => this.SetValue(SearchTextProperty, value);
    }

    /// <summary>
    /// 是否显示“按分类排序”按钮。为 false 时若当前为分类排序且仍允许按名称排序，则自动切换为按名称排序。
    /// </summary>
    public bool ShowSortByCategoryButton
    {
        get => (bool)this.GetValue(ShowSortByCategoryButtonProperty);
        set => this.SetValue(ShowSortByCategoryButtonProperty, value);
    }

    /// <summary>
    /// 是否显示“按名称排序”按钮。为 false 时若当前为名称排序且仍允许按分类排序，则自动切换为按分类排序。
    /// </summary>
    public bool ShowSortByNameButton
    {
        get => (bool)this.GetValue(ShowSortByNameButtonProperty);
        set => this.SetValue(ShowSortByNameButtonProperty, value);
    }

    /// <summary>
    /// 是否显示搜索框。默认 true；设为 false 时仅隐藏 UI，<see cref="SearchText"/> 过滤逻辑不变。
    /// </summary>
    public bool ShowSearchBox
    {
        get => (bool)this.GetValue(ShowSearchBoxProperty);
        set => this.SetValue(ShowSearchBoxProperty, value);
    }

    internal PropertyEditorPool EditorPool => this.editorPool;

    internal void RaiseEditCompleted(PropertyEditCompletedEventArgs args)
    {
        this.EditCompleted?.Invoke(this, args);
    }

    /// <inheritdoc/>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (this.sortCategoryButton != null)
        {
            this.sortCategoryButton.Checked -= this.OnSortCategoryChecked;
            this.sortCategoryButton.Unchecked -= this.OnSortCategoryUnchecked;
        }

        if (this.sortNameButton != null)
        {
            this.sortNameButton.Checked -= this.OnSortNameChecked;
            this.sortNameButton.Unchecked -= this.OnSortNameUnchecked;
        }

        this.sortCategoryButton = this.GetTemplateChild("SortByCategoryButton") as ToggleButton;
        this.sortNameButton = this.GetTemplateChild("SortByNameButton") as ToggleButton;

        this.CoerceSortModeForVisibleButtons();
        this.UpdateSortButtons();

        if (this.sortCategoryButton != null)
        {
            this.sortCategoryButton.Checked += this.OnSortCategoryChecked;
            this.sortCategoryButton.Unchecked += this.OnSortCategoryUnchecked;
        }

        if (this.sortNameButton != null)
        {
            this.sortNameButton.Checked += this.OnSortNameChecked;
            this.sortNameButton.Unchecked += this.OnSortNameUnchecked;
        }
    }

    /// <inheritdoc/>
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        this.ScheduleRefresh();
    }

    private static void OnRefreshPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PropertyPanel panel)
        {
            panel.ScheduleRefresh();
        }
    }

    private static void OnSortModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PropertyPanel panel)
        {
            panel.UpdateSortButtons();
            panel.ScheduleRefresh();
        }
    }

    private static void OnSearchTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PropertyPanel panel)
        {
            panel.RestartSearchTimer();
        }
    }

    private static void OnSortButtonOptionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PropertyPanel panel)
        {
            panel.CoerceSortModeForVisibleButtons();
            panel.UpdateSortButtons();
            panel.ScheduleRefresh();
        }
    }

    /// <summary>
    /// 在排序按钮被隐藏时，将 <see cref="SortMode"/> 收敛到仍可用的排序方式。
    /// </summary>
    private void CoerceSortModeForVisibleButtons()
    {
        if (!this.ShowSortByCategoryButton
            && this.SortMode == PropertySortMode.Category
            && this.ShowSortByNameButton)
        {
            this.SetCurrentValue(SortModeProperty, PropertySortMode.Name);
            return;
        }

        if (!this.ShowSortByNameButton
            && this.SortMode == PropertySortMode.Name
            && this.ShowSortByCategoryButton)
        {
            this.SetCurrentValue(SortModeProperty, PropertySortMode.Category);
        }
    }

    private void OnSortCategoryChecked(object sender, RoutedEventArgs e)
    {
        if (!this.ShowSortByCategoryButton)
        {
            return;
        }

        this.SetCurrentValue(SortModeProperty, PropertySortMode.Category);
    }

    private void OnSortNameChecked(object sender, RoutedEventArgs e)
    {
        if (!this.ShowSortByNameButton)
        {
            return;
        }

        this.SetCurrentValue(SortModeProperty, PropertySortMode.Name);
    }

    private void OnSortCategoryUnchecked(object sender, RoutedEventArgs e)
    {
        // Prevent unchecking - one mode must always be selected
        if (this.SortMode == PropertySortMode.Category && this.sortCategoryButton != null)
        {
            this.sortCategoryButton.IsChecked = true;
        }
    }

    private void OnSortNameUnchecked(object sender, RoutedEventArgs e)
    {
        if (this.SortMode == PropertySortMode.Name && this.sortNameButton != null)
        {
            this.sortNameButton.IsChecked = true;
        }
    }

    private void UpdateSortButtons()
    {
        if (this.sortCategoryButton != null)
        {
            this.sortCategoryButton.Visibility = this.ShowSortByCategoryButton
                ? Visibility.Visible
                : Visibility.Collapsed;
            this.sortCategoryButton.IsEnabled = this.ShowSortByCategoryButton;
            this.sortCategoryButton.IsChecked = this.SortMode == PropertySortMode.Category;
        }

        if (this.sortNameButton != null)
        {
            this.sortNameButton.Visibility = this.ShowSortByNameButton
                ? Visibility.Visible
                : Visibility.Collapsed;
            this.sortNameButton.IsEnabled = this.ShowSortByNameButton;
            this.sortNameButton.IsChecked = this.SortMode == PropertySortMode.Name;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        this.searchTimer?.Stop();
    }

    private void RestartSearchTimer()
    {
        if (this.searchTimer == null)
        {
            this.searchTimer = new DispatcherTimer(DispatcherPriority.Background, this.Dispatcher)
            {
                Interval = SearchDebounce,
            };
            this.searchTimer.Tick += (s, e) =>
            {
                this.searchTimer!.Stop();
                this.ScheduleRefresh();
            };
        }

        this.searchTimer.Stop();
        this.searchTimer.Start();
    }

    private void ScheduleRefresh()
    {
        if (this.refreshPending)
        {
            return;
        }

        this.refreshPending = true;
        this.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(this.Refresh));
    }

    private void OnGroupToggled(PropertyGroupRow group)
    {
        if (group.IsExpanded)
        {
            this.collapsedGroups.Remove(group.GroupName);
        }
        else
        {
            this.collapsedGroups.Add(group.GroupName);
        }

        this.ScheduleRefresh();
    }

    private void Refresh()
    {
        this.refreshPending = false;

        var owners = this.ResolveSelection();
        if (owners.Length == 0)
        {
            this.rows.ReplaceAll(Array.Empty<PropertyRow>());
            return;
        }

        var metadata = PropertyMetadataCache.Get(owners[0].GetType());
        var types = owners.Length > 1 ? owners.Select(o => PropertyMetadataCache.Get(o.GetType())).ToArray() : null;
        var search = this.SearchText;
        var hasSearch = !string.IsNullOrWhiteSpace(search);
        var source =  metadata.Properties;

        var result = new List<PropertyRow>(source.Length + 8);

        if (this.SortMode == PropertySortMode.Name)
        {
            foreach (var m in source)
            {
                if (hasSearch && !m.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var row = this.CreateRow(owners, types, m);
                if (row != null)
                {
                    result.Add(row);
                }
            }
        }
        else
        {
            var groups = new Dictionary<string, PropertyGroupRow>();
            foreach (var m in source)
            {
                if (hasSearch && !m.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var itemRow = this.CreateRow(owners, types, m);
                if (itemRow == null)
                {
                    continue;
                }

                if (m.GroupName == null)
                {
                    result.Add(itemRow);
                    continue;
                }

                if (!groups.TryGetValue(m.GroupName, out var group))
                {
                    group = new PropertyGroupRow(m.GroupName, !this.collapsedGroups.Contains(m.GroupName), this.OnGroupToggled);
                    groups[m.GroupName] = group;
                }

                group.Children.Add(itemRow);
            }

            foreach (var group in groups.Values.OrderBy(g => g.GroupName))
            {
                result.Add(group);
                if (group.IsExpanded)
                {
                    result.AddRange(group.Children);
                }
            }
        }

        this.rows.ReplaceAll(result);
    }

    private object[] ResolveSelection()
    {
        var list = new List<object>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (this.SelectedObjects != null)
        {
            foreach (var item in this.SelectedObjects)
            {
                if (item != null && seen.Add(item))
                {
                    list.Add(item);
                }
            }
        }

        if (list.Count == 0 && this.SelectedObject != null)
        {
            list.Add(this.SelectedObject);
        }

        return list.ToArray();
    }

    /// <summary>
    /// Creates a row for the property. With several objects the first object is the baseline and the property is kept
    /// only when every object has it with the same type, display name and editor configuration, and it is writable.
    /// </summary>
    private PropertyItemRow? CreateRow(object[] owners, TypeMetadata[]? types, PropertyPanelMetadata m)
    {
        if (types == null)
        {
            return new PropertyItemRow(this, owners, m, null);
        }

        if (m.IsReadOnly)
        {
            return null;
        }

        var metadatas = new PropertyPanelMetadata[owners.Length];
        metadatas[0] = m;
        var allSame = true;
        for (var i = 1; i < types.Length; i++)
        {
            var other = types[i].Find(m.Name);
            if (other == null
                || other.IsReadOnly
                || other.PropertyType != m.PropertyType
                || !string.Equals(other.DisplayName, m.DisplayName, StringComparison.CurrentCulture)
                || other.Attribute.Editor != m.Attribute.Editor
                || other.Attribute.EditorElementType != m.Attribute.EditorElementType
                || other.Attribute.Converter != m.Attribute.Converter
                || other.Attribute.Min != m.Attribute.Min
                || other.Attribute.Max != m.Attribute.Max
                || other.Attribute.Step != m.Attribute.Step
                || other.FileAttribute?.Extension != m.FileAttribute?.Extension
                || other.ComboBoxAttribute?.ItemsSourcePath != m.ComboBoxAttribute?.ItemsSourcePath
                || other.ComboBoxAttribute?.DisplayMemberPath != m.ComboBoxAttribute?.DisplayMemberPath
                || other.ComboBoxAttribute?.SelectedValuePath != m.ComboBoxAttribute?.SelectedValuePath
                || other.Attribute.DisplayNameOnSeparateLine != m.Attribute.DisplayNameOnSeparateLine)
            {
                return null;
            }

            metadatas[i] = other;
            allSame &= ReferenceEquals(other, m);
        }

        return new PropertyItemRow(this, owners, m, allSame ? null : metadatas);
    }

    private sealed class RowCollection : ObservableCollection<PropertyRow>
    {
        public void ReplaceAll(IReadOnlyList<PropertyRow> newRows)
        {
            this.CheckReentrancy();
            this.Items.Clear();
            foreach (var row in newRows)
            {
                this.Items.Add(row);
            }

            this.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(this.Count)));
            this.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
            this.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }
}
