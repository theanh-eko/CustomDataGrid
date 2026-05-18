using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace CustomDataGrid.Interfaces;

/// <summary>
/// Implement this interface on your ViewModel to provide merge cell definitions.
/// The grid calls GetMergeRanges() after data is loaded to build merge lookup tables.
/// </summary>
public interface IMergeCellProvider
{
    IEnumerable<CellMergeRange> GetMergeRanges(IList<object> items);
}

/// <summary>
/// Defines a rectangular merge region in the grid.
/// The cell at (Row, Column) is the "master" cell and spans RowSpan rows and ColumnSpan columns.
/// All other cells in the region are hidden (covered).
/// </summary>
public class CellMergeRange
{
    /// <summary>Zero-based row index of the top-left cell of this merge region.</summary>
    public int Row { get; set; }

    /// <summary>Zero-based column index of the top-left cell of this merge region.</summary>
    public int Column { get; set; }

    /// <summary>Number of rows this merge spans (minimum 1).</summary>
    public int RowSpan { get; set; } = 1;

    /// <summary>Number of columns this merge spans (minimum 1).</summary>
    public int ColumnSpan { get; set; } = 1;

    /// <summary>Returns true if this range covers the given cell (including the master cell).</summary>
    public bool Covers(int row, int col)
        => row >= Row && row < Row + RowSpan
        && col >= Column && col < Column + ColumnSpan;

    /// <summary>Returns true if (row, col) is the master (top-left) cell of this range.</summary>
    public bool IsMaster(int row, int col)
        => row == Row && col == Column;

    public override string ToString()
        => $"[R{Row}C{Column} span={RowSpan}x{ColumnSpan}]";
}

/// <summary>
/// CellPosition model - identifies a specific cell by row/column
/// </summary>
public class CellPosition
{
    public int Row { get; }
    public int Column { get; }

    public CellPosition(int row, int column)
    {
        Row = row;
        Column = column;
    }

    public override string ToString() => $"Row={Row}, Column={Column}";

    public override bool Equals(object? obj)
        => obj is CellPosition other && other.Row == Row && other.Column == Column;

    public override int GetHashCode() => HashCode.Combine(Row, Column);
}

/// <summary>Internal record stored in Border.Tag for click handling.</summary>
internal record CellTag(int Row, int Col);

/// <summary>
/// Column definition for MergedDataGrid.
/// Set PropertyName to bind to a data source property via reflection.
/// Optionally set CellTemplate for custom cell rendering.
/// </summary>
public class MergedGridColumn : DependencyObject
{
    // ────────────────────────────── Header ──────────────────────────────

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(object), typeof(MergedGridColumn),
            new PropertyMetadata(null));

    /// <summary>Column header text or object (displayed in the header row).</summary>
    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    // ────────────────────────────── PropertyName ──────────────────────────────

    public static readonly DependencyProperty PropertyNameProperty =
        DependencyProperty.Register(nameof(PropertyName), typeof(string), typeof(MergedGridColumn),
            new PropertyMetadata(string.Empty));

    /// <summary>
    /// Name of the data model property to display in this column.
    /// Resolved via reflection with caching for performance.
    /// </summary>
    public string PropertyName
    {
        get => (string)GetValue(PropertyNameProperty);
        set => SetValue(PropertyNameProperty, value);
    }

    // ────────────────────────────── Width ──────────────────────────────

    public static readonly DependencyProperty WidthProperty =
        DependencyProperty.Register(nameof(Width), typeof(double), typeof(MergedGridColumn),
            new PropertyMetadata(120.0));

    /// <summary>Column width in device-independent pixels.</summary>
    public double Width
    {
        get => (double)GetValue(WidthProperty);
        set => SetValue(WidthProperty, value);
    }

    // ────────────────────────────── HorizontalContentAlignment ──────────────────────────────

    public static readonly DependencyProperty HorizontalContentAlignmentProperty =
        DependencyProperty.Register(nameof(HorizontalContentAlignment), typeof(HorizontalAlignment),
            typeof(MergedGridColumn), new PropertyMetadata(HorizontalAlignment.Left));

    /// <summary>Horizontal alignment of cell text content.</summary>
    public HorizontalAlignment HorizontalContentAlignment
    {
        get => (HorizontalAlignment)GetValue(HorizontalContentAlignmentProperty);
        set => SetValue(HorizontalContentAlignmentProperty, value);
    }

    // ────────────────────────────── CellTemplate ──────────────────────────────

    public static readonly DependencyProperty CellTemplateProperty =
        DependencyProperty.Register(nameof(CellTemplate), typeof(DataTemplate), typeof(MergedGridColumn),
            new PropertyMetadata(null));

    /// <summary>
    /// Optional DataTemplate for custom cell rendering.
    /// DataContext of the template is the cell value (result of property reflection).
    /// </summary>
    public DataTemplate? CellTemplate
    {
        get => (DataTemplate?)GetValue(CellTemplateProperty);
        set => SetValue(CellTemplateProperty, value);
    }

    // ────────────────────────────── HeaderTemplate ──────────────────────────────

    public static readonly DependencyProperty HeaderTemplateProperty =
        DependencyProperty.Register(nameof(HeaderTemplate), typeof(DataTemplate), typeof(MergedGridColumn),
            new PropertyMetadata(null));

    /// <summary>Optional DataTemplate for custom header rendering.</summary>
    public DataTemplate? HeaderTemplate
    {
        get => (DataTemplate?)GetValue(HeaderTemplateProperty);
        set => SetValue(HeaderTemplateProperty, value);
    }

    // ────────────────────────────── MinWidth ──────────────────────────────

    public static readonly DependencyProperty MinWidthProperty =
        DependencyProperty.Register(nameof(MinWidth), typeof(double), typeof(MergedGridColumn),
            new PropertyMetadata(30.0));

    public double MinWidth
    {
        get => (double)GetValue(MinWidthProperty);
        set => SetValue(MinWidthProperty, value);
    }

    // ────────────────────────────── IsVisible ──────────────────────────────

    public static readonly DependencyProperty IsVisibleProperty =
        DependencyProperty.Register(nameof(IsVisible), typeof(bool), typeof(MergedGridColumn),
            new PropertyMetadata(true));

    public bool IsVisible
    {
        get => (bool)GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }
}

/// <summary>
/// Fixed header panel that renders column headers.
/// Syncs horizontal offset with the main ScrollViewer via UpdateHorizontalOffset().
/// Uses TranslateTransform on inner Canvas for efficient panning (single render invalidation).
/// </summary>
public class MergeHeaderPanel : FrameworkElement
{
    // ─── Visual tree ───────────────────────────────────────────────────
    private readonly Canvas _canvas;
    private readonly TranslateTransform _translateTransform;
    private readonly List<Border> _cells = new();

    // ─── Layout data ───────────────────────────────────────────────────
    private IList<MergedGridColumn>? _columns;
    private double[] _columnOffsets = Array.Empty<double>();
    private double _headerHeight = 38.0;

    // ─── Brushes (frozen for performance) ──────────────────────────────
    private static readonly SolidColorBrush HeaderBg = Freeze(Color.FromRgb(248, 249, 250));
    private static readonly SolidColorBrush HeaderBorder = Freeze(Color.FromRgb(206, 212, 218));
    private static readonly SolidColorBrush SortBg = Freeze(Color.FromRgb(225, 232, 240));

    private static SolidColorBrush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public MergeHeaderPanel()
    {
        _translateTransform = new TranslateTransform();
        _canvas = new Canvas
        {
            SnapsToDevicePixels = true,
            RenderTransform = _translateTransform,
        };
        AddVisualChild(_canvas);
        AddLogicalChild(_canvas);
        ClipToBounds = true;
    }

    // ─── Visual tree overrides ─────────────────────────────────────────
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _canvas;

    // ─── Public API ────────────────────────────────────────────────────

    /// <summary>Rebuild header cells from column definitions.</summary>
    public void Initialize(IList<MergedGridColumn> columns, double headerHeight)
    {
        _columns = columns;
        _headerHeight = headerHeight;

        _canvas.Children.Clear();
        _cells.Clear();

        // Pre-compute cumulative column offsets
        _columnOffsets = new double[columns.Count + 1];
        for (int i = 0; i < columns.Count; i++)
            _columnOffsets[i + 1] = _columnOffsets[i] + columns[i].Width;

        for (int i = 0; i < columns.Count; i++)
        {
            if (!columns[i].IsVisible) continue;

            var cell = BuildHeaderCell(columns[i], i);
            Canvas.SetLeft(cell, _columnOffsets[i]);
            Canvas.SetTop(cell, 0);
            _canvas.Children.Add(cell);
            _cells.Add(cell);
        }

        InvalidateMeasure();
    }

    /// <summary>Called by the parent grid when horizontal scroll changes.</summary>
    public void UpdateHorizontalOffset(double offset)
    {
        _translateTransform.X = -offset;
    }

    // ─── Private helpers ───────────────────────────────────────────────

    private Border BuildHeaderCell(MergedGridColumn col, int index)
    {
        var border = new Border
        {
            Width = col.Width,
            Height = _headerHeight,
            Background = HeaderBg,
            BorderBrush = HeaderBorder,
            BorderThickness = new Thickness(0, 0, 1, 2),
            SnapsToDevicePixels = true,
            Cursor = System.Windows.Input.Cursors.Arrow,
        };

        UIElement content;
        if (col.HeaderTemplate != null)
        {
            content = new ContentPresenter
            {
                Content = col.Header,
                ContentTemplate = col.HeaderTemplate,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(8, 0, 8, 0),
            };
        }
        else
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tb = new TextBlock
            {
                Text = col.Header?.ToString() ?? "",
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = new SolidColorBrush(Color.FromRgb(52, 58, 64)),
            };
            Grid.SetColumn(tb, 0);
            grid.Children.Add(tb);

            content = new Border
            {
                Padding = new Thickness(8, 0, 8, 0),
                Child = grid,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        border.Child = content;
        return border;
    }

    // ─── Layout ────────────────────────────────────────────────────────

    protected override Size MeasureOverride(Size availableSize)
    {
        _canvas.Measure(new Size(double.PositiveInfinity, _headerHeight));
        return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, _headerHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _canvas.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
        return finalSize;
    }
}

/// <summary>
/// Core rendering surface for MergedDataGrid.
///
/// Design overview:
///  - Inherits Canvas; Width/Height set to total data size so the parent ScrollViewer
///    shows correct scrollbars without any special MeasureOverride override.
///  - Row virtualization: only cells for visible rows (± buffer) are created/active.
///  - Cell pool recycling: Border elements are hidden (Visibility.Collapsed) rather than
///    removed from the visual tree, which avoids expensive add/remove operations.
///  - Merge lookup: two dictionaries for O(1) merge lookup per cell.
///  - PropertyInfo caching: reflection results cached per (Type, PropertyName) pair.
/// </summary>
public class MergeSurface : Canvas
{
    // ─── Cell pool ────────────────────────────────────────────────────
    private readonly List<Border> _pool = new();  // invisible recycled cells
    private readonly List<ActiveCell> _active = new(); // currently visible cells

    private record ActiveCell(Border Border, int Row, int Col);

    // ─── Owner reference ─────────────────────────────────────────────
    private MergedDataGrid? _owner;

    // ─── Data ────────────────────────────────────────────────────────
    private IList<object>? _items;
    private IList<MergedGridColumn>? _columns;

    // ─── Merge lookup tables ─────────────────────────────────────────
    // _mergeStarts: master cell (r,c) -> CellMergeRange
    private Dictionary<(int r, int c), CellMergeRange> _mergeStarts = new();
    // _coveredCells: cells that are NOT master (should not render)
    private HashSet<(int r, int c)> _coveredCells = new();

    // ─── Layout ──────────────────────────────────────────────────────
    private double _rowHeight;
    private double[] _columnOffsets = Array.Empty<double>(); // length = cols+1
    private double _totalWidth;
    private double _totalHeight;

    // ─── Viewport state ──────────────────────────────────────────────
    private int _firstVisibleRow = -1;
    private int _lastVisibleRow = -1;
    private double _scrollOffsetY;

    // ─── Selection ───────────────────────────────────────────────────
    private int _selectedRow = -1;

    // ─── PropertyInfo cache (avoids repeated reflection) ─────────────
    private static readonly Dictionary<(Type, string), PropertyInfo?> PropCache = new();

    // ─── Frozen brushes ──────────────────────────────────────────────
    private static readonly SolidColorBrush BorderBrush = Freeze(Color.FromRgb(222, 226, 230));
    private static readonly SolidColorBrush NormalBg = Brushes.White;
    private static readonly SolidColorBrush AltRowBg = Freeze(Color.FromRgb(248, 249, 250));
    private static readonly SolidColorBrush SelectedBg = Freeze(Color.FromRgb(208, 227, 252));
    private static readonly SolidColorBrush SelectedFg = Freeze(Color.FromRgb(13, 110, 253));

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    // ─────────────────────────────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Full re-initialization: rebuild merge tables, recalculate layout, reset viewport.
    /// Call this when ItemsSource, Columns, or MergeProvider changes.
    /// </summary>
    public void Initialize(
        MergedDataGrid owner,
        IList<object> items,
        IList<MergedGridColumn> columns,
        IEnumerable<CellMergeRange> mergeRanges,
        double rowHeight)
    {
        _owner = owner;
        _items = items;
        _columns = columns;
        _rowHeight = rowHeight;

        // ── Build merge lookup ────────────────────────────────────────
        _mergeStarts.Clear();
        _coveredCells.Clear();

        foreach (var range in mergeRanges)
        {
            // Validate and clamp range bounds
            int rEnd = Math.Min(range.Row + range.RowSpan, items.Count);
            int cEnd = Math.Min(range.Column + range.ColumnSpan, columns.Count);

            _mergeStarts[(range.Row, range.Column)] = range;

            for (int r = range.Row; r < rEnd; r++)
                for (int c = range.Column; c < cEnd; c++)
                {
                    if (r != range.Row || c != range.Column)
                        _coveredCells.Add((r, c));
                }
        }

        // ── Compute column offsets ────────────────────────────────────
        int colCount = columns.Count;
        _columnOffsets = new double[colCount + 1];
        for (int i = 0; i < colCount; i++)
            _columnOffsets[i + 1] = _columnOffsets[i] + columns[i].Width;

        _totalWidth = _columnOffsets[colCount];
        _totalHeight = items.Count * _rowHeight;

        // Setting Width/Height makes the ScrollViewer show correct scrollbars
        Width = _totalWidth;
        Height = _totalHeight;

        // Reset so UpdateVisibleRange triggers a full rebuild
        _firstVisibleRow = -1;
        _lastVisibleRow = -1;
    }

    /// <summary>
    /// Called by MergedDataGrid on every ScrollChanged and SizeChanged event.
    /// Calculates visible row range and rebuilds cells only when the range changes.
    /// </summary>
    public void UpdateVisibleRange(double scrollOffsetY, double viewportHeight)
    {
        if (_items == null || _rowHeight <= 0) return;

        _scrollOffsetY = scrollOffsetY;

        // Calculate visible rows with one-row buffer on each side
        int newFirst = Math.Max(0, (int)(scrollOffsetY / _rowHeight) - 1);
        int newLast = Math.Min(
            (_items.Count) - 1,
            (int)((scrollOffsetY + viewportHeight) / _rowHeight) + 2);

        // Extend first row to capture merges that START before the visible area
        // but EXTEND into it (e.g., a row-span merge).
        foreach (var (_, range) in _mergeStarts)
        {
            if (range.Row < newFirst && range.Row + range.RowSpan > newFirst)
                newFirst = Math.Max(0, range.Row);
        }

        if (newFirst == _firstVisibleRow && newLast == _lastVisibleRow)
            return;

        _firstVisibleRow = newFirst;
        _lastVisibleRow = newLast;
        RebuildVisibleCells();
    }

    /// <summary>Update selection highlight without full rebuild.</summary>
    public void SetSelectedRow(int row)
    {
        _selectedRow = row;
        foreach (var ac in _active)
            ac.Border.Background = GetBackground(ac.Row);
    }

    // ─────────────────────────────────────────────────────────────────
    // Private rendering
    // ─────────────────────────────────────────────────────────────────

    private void RebuildVisibleCells()
    {
        // ── Return all active cells to pool ───────────────────────────
        foreach (var ac in _active)
        {
            ac.Border.Visibility = Visibility.Collapsed;
            _pool.Add(ac.Border);
        }
        _active.Clear();

        if (_items == null || _columns == null) return;

        int rowCount = _items.Count;
        int colCount = _columns.Count;

        for (int row = _firstVisibleRow; row <= _lastVisibleRow; row++)
        {
            if (row < 0 || row >= rowCount) continue;

            for (int col = 0; col < colCount; col++)
            {
                // Skip covered cells (they are rendered by their master)
                if (_coveredCells.Contains((row, col))) continue;

                // Determine effective merge range (1x1 if not merged)
                if (!_mergeStarts.TryGetValue((row, col), out var range))
                    range = new CellMergeRange { Row = row, Column = col, RowSpan = 1, ColumnSpan = 1 };

                // ── Calculate pixel bounds ────────────────────────────
                double x = _columnOffsets[col];
                double y = row * _rowHeight;
                double w = _columnOffsets[Math.Min(col + range.ColumnSpan, colCount)] - x;
                double h = range.RowSpan * _rowHeight;

                // ── Get data value ────────────────────────────────────
                var item = _items[row];
                var column = _columns[col];
                var value = GetCellValue(item, column);

                // ── Get or create a cell element ─────────────────────
                var cell = AcquireCell();
                ConfigureCell(cell, row, col, value, column, x, y, w, h);
                _active.Add(new ActiveCell(cell, row, col));
            }
        }
    }

    private Border AcquireCell()
    {
        if (_pool.Count > 0)
        {
            var recycled = _pool[^1];
            _pool.RemoveAt(_pool.Count - 1);
            recycled.Visibility = Visibility.Visible;
            return recycled;
        }

        // Create a brand-new cell element
        var border = new Border
        {
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 1, 1),
            ClipToBounds = true,
            SnapsToDevicePixels = true,
        };
        border.MouseLeftButtonDown += OnCellClick;
        Children.Add(border);
        return border;
    }

    private void ConfigureCell(
        Border cell, int row, int col, object? value,
        MergedGridColumn column,
        double x, double y, double w, double h)
    {
        // Position on canvas
        SetLeft(cell, x);
        SetTop(cell, y);
        cell.Width = w;
        cell.Height = h;
        cell.Tag = new CellTag(row, col);

        // Background
        cell.Background = GetBackground(row);

        // ── Content ──────────────────────────────────────────────────
        if (column.CellTemplate != null)
        {
            // Custom DataTemplate: content is the cell value
            ContentPresenter cp;
            if (cell.Child is ContentPresenter existing)
                cp = existing;
            else
            {
                cp = new ContentPresenter
                {
                    Margin = new Thickness(4, 2, 4, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                cell.Child = cp;
            }
            cp.ContentTemplate = column.CellTemplate;
            cp.Content = value;
        }
        else
        {
            // Default: TextBlock
            TextBlock tb;
            if (cell.Child is TextBlock existingTb)
                tb = existingTb;
            else
            {
                tb = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(8, 0, 8, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(33, 37, 41)),
                };
                cell.Child = tb;
            }
            tb.Text = value?.ToString() ?? string.Empty;
            tb.HorizontalAlignment = column.HorizontalContentAlignment;
        }
    }

    private SolidColorBrush GetBackground(int row)
    {
        if (row == _selectedRow) return SelectedBg;
        return row % 2 == 0 ? NormalBg : AltRowBg;
    }

    // ─────────────────────────────────────────────────────────────────
    // Cell value via cached reflection
    // ─────────────────────────────────────────────────────────────────

    private static object? GetCellValue(object item, MergedGridColumn column)
    {
        if (string.IsNullOrEmpty(column.PropertyName)) return null;

        var key = (item.GetType(), column.PropertyName);
        if (!PropCache.TryGetValue(key, out var prop))
        {
            prop = item.GetType().GetProperty(column.PropertyName,
                BindingFlags.Public | BindingFlags.Instance);
            PropCache[key] = prop;
        }
        return prop?.GetValue(item);
    }

    // ─────────────────────────────────────────────────────────────────
    // Interaction
    // ─────────────────────────────────────────────────────────────────

    private void OnCellClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border b || b.Tag is not CellTag tag) return;

        _selectedRow = tag.Row;

        // Update backgrounds without a full rebuild (fast path)
        foreach (var ac in _active)
            ac.Border.Background = GetBackground(ac.Row);

        _owner?.OnCellSelected(tag.Row, tag.Col);
        e.Handled = true;
    }

    // ─────────────────────────────────────────────────────────────────
    // Layout override
    // ─────────────────────────────────────────────────────────────────

    protected override Size MeasureOverride(Size constraint)
    {
        // Measure each child so WPF layout is satisfied
        foreach (UIElement child in InternalChildren)
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        // Return total data size — this drives the ScrollViewer's extent
        return new Size(_totalWidth, _totalHeight);
    }
}

/// <summary>
/// Custom WPF DataGrid with flexible cell merging support.
///
/// Key features:
///  - Vertical and horizontal cell merging via IMergeCellProvider.
///  - MVVM-friendly: bind ItemsSource and MergeCellProvider from ViewModel.
///  - Row virtualization for performance with large datasets.
///  - Cell pool recycling inside MergeSurface for smooth scrolling.
///  - Custom column templates (CellTemplate, HeaderTemplate).
///  - Row selection with SelectedItem / SelectedCell two-way binding.
///
/// Usage:
///   1. Define Columns in XAML (static) or bind (dynamic).
///   2. Bind ItemsSource to an ObservableCollection.
///   3. Implement IMergeCellProvider on your ViewModel.
///   4. Bind MergeCellProvider="{Binding}" if ViewModel implements the interface.
/// </summary>
[TemplatePart(Name = PartScrollViewer, Type = typeof(ScrollViewer))]
[TemplatePart(Name = PartMergeSurface, Type = typeof(MergeSurface))]
[TemplatePart(Name = PartHeaderPanel, Type = typeof(MergeHeaderPanel))]
public class MergedDataGrid : Control
{
    private const string PartScrollViewer = "PART_ScrollViewer";
    private const string PartMergeSurface = "PART_MergeSurface";
    private const string PartHeaderPanel = "PART_HeaderPanel";

    static MergedDataGrid()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(typeof(MergedDataGrid)));
    }

    // ─────────────────────────────────────────────────────────────────
    // Dependency Properties
    // ─────────────────────────────────────────────────────────────────

    // ItemsSource ─────────────────────────────────────────────────────
    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(System.Collections.IEnumerable),
            typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(null, OnItemsSourceChanged));

    public System.Collections.IEnumerable? ItemsSource
    {
        get => (System.Collections.IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    // MergeCellProvider ────────────────────────────────────────────────
    public static readonly DependencyProperty MergeCellProviderProperty =
        DependencyProperty.Register(nameof(MergeCellProvider), typeof(IMergeCellProvider),
            typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(null, OnMergeCellProviderChanged));

    public IMergeCellProvider? MergeCellProvider
    {
        get => (IMergeCellProvider?)GetValue(MergeCellProviderProperty);
        set => SetValue(MergeCellProviderProperty, value);
    }

    // RowHeight ────────────────────────────────────────────────────────
    public static readonly DependencyProperty RowHeightProperty =
        DependencyProperty.Register(nameof(RowHeight), typeof(double), typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(34.0, OnLayoutPropertyChanged));

    public double RowHeight
    {
        get => (double)GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    // HeaderHeight ─────────────────────────────────────────────────────
    public static readonly DependencyProperty HeaderHeightProperty =
        DependencyProperty.Register(nameof(HeaderHeight), typeof(double), typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(38.0, OnLayoutPropertyChanged));

    public double HeaderHeight
    {
        get => (double)GetValue(HeaderHeightProperty);
        set => SetValue(HeaderHeightProperty, value);
    }

    // SelectedItem ─────────────────────────────────────────────────────
    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(nameof(SelectedItem), typeof(object), typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    // SelectedCell ─────────────────────────────────────────────────────
    public static readonly DependencyProperty SelectedCellProperty =
        DependencyProperty.Register(nameof(SelectedCell), typeof(CellPosition), typeof(MergedDataGrid),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public CellPosition? SelectedCell
    {
        get => (CellPosition?)GetValue(SelectedCellProperty);
        set => SetValue(SelectedCellProperty, value);
    }

    // AlternateRowBackground ────────────────────────────────────────────
    public static readonly DependencyProperty ShowAlternateRowBackgroundProperty =
        DependencyProperty.Register(nameof(ShowAlternateRowBackground), typeof(bool),
            typeof(MergedDataGrid), new PropertyMetadata(true));

    public bool ShowAlternateRowBackground
    {
        get => (bool)GetValue(ShowAlternateRowBackgroundProperty);
        set => SetValue(ShowAlternateRowBackgroundProperty, value);
    }

    // ─────────────────────────────────────────────────────────────────
    // CLR Properties (not DPs — supports XAML inline collection syntax)
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Column definitions. Set in XAML using the nested property syntax:
    /// <![CDATA[
    ///   <grid:MergedDataGrid.Columns>
    ///     <grid:MergedGridColumn Header="Name" PropertyName="Name" Width="150"/>
    ///   </grid:MergedDataGrid.Columns>
    /// ]]>
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<MergedGridColumn> Columns { get; }
        = new System.Collections.ObjectModel.ObservableCollection<MergedGridColumn>();

    // ─────────────────────────────────────────────────────────────────
    // Internal state
    // ─────────────────────────────────────────────────────────────────

    internal List<object> InternalItems { get; } = new();

    private ScrollViewer? _scrollViewer;
    private MergeSurface? _mergeSurface;
    private MergeHeaderPanel? _headerPanel;

    // ─────────────────────────────────────────────────────────────────
    // Constructor
    // ─────────────────────────────────────────────────────────────────

    public MergedDataGrid()
    {
        Columns.CollectionChanged += (_, _) => Refresh();
        Focusable = true;
    }

    // ─────────────────────────────────────────────────────────────────
    // Template
    // ─────────────────────────────────────────────────────────────────

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // Detach old handlers
        if (_scrollViewer != null)
        {
            _scrollViewer.ScrollChanged -= OnScrollChanged;
            _scrollViewer.SizeChanged -= OnScrollViewerSizeChanged;
        }

        _scrollViewer = GetTemplateChild(PartScrollViewer) as ScrollViewer;
        _mergeSurface = GetTemplateChild(PartMergeSurface) as MergeSurface;
        _headerPanel = GetTemplateChild(PartHeaderPanel) as MergeHeaderPanel;

        if (_scrollViewer != null)
        {
            _scrollViewer.ScrollChanged += OnScrollChanged;
            _scrollViewer.SizeChanged += OnScrollViewerSizeChanged;
        }

        Refresh();
    }

    // ─────────────────────────────────────────────────────────────────
    // Event handlers
    // ─────────────────────────────────────────────────────────────────

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        _mergeSurface?.UpdateVisibleRange(e.VerticalOffset, _scrollViewer!.ViewportHeight);

        if (e.HorizontalChange != 0)
            _headerPanel?.UpdateHorizontalOffset(e.HorizontalOffset);

        // FIX: đồng bộ header mỗi khi scroll state thay đổi
        // (ViewportWidth thay đổi khi scrollbar xuất hiện/ẩn)
        SyncHeaderMargin();

    }

    private void OnScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _mergeSurface?.UpdateVisibleRange(
            _scrollViewer?.VerticalOffset ?? 0,
            _scrollViewer?.ViewportHeight ?? ActualHeight);

        // FIX: đồng bộ header khi cửa sổ thay đổi kích thước
        SyncHeaderMargin();

    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var grid = (MergedDataGrid)d;

        // Unsubscribe from old INotifyCollectionChanged
        if (e.OldValue is INotifyCollectionChanged oldNotify)
            oldNotify.CollectionChanged -= grid.OnSourceCollectionChanged;

        grid.RebuildInternalItems();

        // Subscribe to new INotifyCollectionChanged
        if (e.NewValue is INotifyCollectionChanged newNotify)
            newNotify.CollectionChanged += grid.OnSourceCollectionChanged;

        grid.Refresh();
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildInternalItems();
        Refresh();
    }

    private static void OnMergeCellProviderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((MergedDataGrid)d).Refresh();

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((MergedDataGrid)d).Refresh();

    // ─────────────────────────────────────────────────────────────────
    // Refresh
    // ─────────────────────────────────────────────────────────────────

    private void RebuildInternalItems()
    {
        InternalItems.Clear();
        if (ItemsSource != null)
            foreach (var item in ItemsSource)
                InternalItems.Add(item);
    }

    /// <summary>
    /// Full refresh: rebuilds merge tables and redraws all visible cells.
    /// Called automatically when ItemsSource, Columns, or MergeProvider changes.
    /// You can also call this manually after programmatic data changes.
    /// </summary>
    public void Refresh()
    {
        // System.Diagnostics.Debug.WriteLine(
        //$"Refresh: surface={_mergeSurface != null}, " +
        //$"cols={Columns.Count}, items={InternalItems.Count}");

        if (_mergeSurface == null || Columns.Count == 0) return;

        var visibleCols = Columns.Where(c => c.IsVisible).ToList();
        var mergeRanges = MergeCellProvider?.GetMergeRanges(InternalItems)
                          ?? Enumerable.Empty<CellMergeRange>();

        _headerPanel?.Initialize(visibleCols, HeaderHeight);

        _mergeSurface.Initialize(
            this,
            InternalItems,
            visibleCols,
            mergeRanges,
            RowHeight);

        _mergeSurface.UpdateVisibleRange(
            _scrollViewer?.VerticalOffset ?? 0,
            _scrollViewer?.ViewportHeight ?? ActualHeight);

        // FIX: đồng bộ header sau khi rebuild
        SyncHeaderMargin();
    }

    // ─────────────────────────────────────────────────────────────────
    // Called back from MergeSurface on cell click
    // ─────────────────────────────────────────────────────────────────

    internal void OnCellSelected(int row, int col)
    {
        if (row >= 0 && row < InternalItems.Count)
        {
            SelectedItem = InternalItems[row];
            SelectedCell = new CellPosition(row, col);
            _mergeSurface?.SetSelectedRow(row);
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Keyboard navigation
    // ─────────────────────────────────────────────────────────────────

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (SelectedCell == null) return;

        int row = SelectedCell.Row;
        int col = SelectedCell.Column;

        switch (e.Key)
        {
            case Key.Down: row = Math.Min(row + 1, InternalItems.Count - 1); break;
            case Key.Up: row = Math.Max(row - 1, 0); break;
            case Key.Right: col = Math.Min(col + 1, Columns.Count - 1); break;
            case Key.Left: col = Math.Max(col - 1, 0); break;
            default: return;
        }

        OnCellSelected(row, col);

        // Scroll to keep selected row in view
        if (_scrollViewer != null)
        {
            double rowTop = row * RowHeight;
            double rowBottom = rowTop + RowHeight;
            double viewTop = _scrollViewer.VerticalOffset;
            double viewBottom = viewTop + _scrollViewer.ViewportHeight;

            if (rowTop < viewTop)
                _scrollViewer.ScrollToVerticalOffset(rowTop);
            else if (rowBottom > viewBottom)
                _scrollViewer.ScrollToVerticalOffset(rowBottom - _scrollViewer.ViewportHeight);
        }

        e.Handled = true;
    }

    // ── 1. Thêm method này vào class MergedDataGrid ───────────────────────────────

    /// <summary>
    /// Đồng bộ right-margin của header panel với chiều rộng scrollbar dọc.
    /// Gọi mỗi khi ScrollViewer thay đổi kích thước hoặc scroll state.
    /// </summary>
    private void SyncHeaderMargin()
    {
        if (_headerPanel == null || _scrollViewer == null) return;

        // ActualWidth - ViewportWidth = chiều rộng của vertical scrollbar
        // (bằng 0 khi scrollbar không hiển thị, bằng 10 khi đang hiển thị)
        double scrollbarWidth = Math.Max(0, _scrollViewer.ActualWidth - _scrollViewer.ViewportWidth);
        _headerPanel.Margin = new Thickness(0, 0, scrollbarWidth, 0);
    }
}

public abstract class BaseViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

// ─────────────────────────────────────────────────────────────────────
// Data model
// ─────────────────────────────────────────────────────────────────────

public class SalesItem
{
    public string Region { get; set; } = "";
    public string Zone { get; set; } = "";
    public string Quarter { get; set; } = "";
    public string Product { get; set; } = "";
    public decimal Revenue { get; set; }
    public int Units { get; set; }
    public string Growth { get; set; } = "";
    public string Status { get; set; } = "";
}

// ─────────────────────────────────────────────────────────────────────
// ViewModel
// ─────────────────────────────────────────────────────────────────────

public class MainViewModel : BaseViewModel, IMergeCellProvider
{
    // ── Public data ───────────────────────────────────────────────────
    public ObservableCollection<SalesItem> SalesData { get; } = new();
    public ObservableCollection<MergedGridColumn> Columns { get; } = new();

    // ── UI state ─────────────────────────────────────────────────────
    private int _rowCount = 5000;
    public int RowCount
    {
        get => _rowCount;
        set { Set(ref _rowCount, value); }
    }

    private SalesItem? _selectedItem;
    public SalesItem? SelectedItem
    {
        get => _selectedItem;
        set => Set(ref _selectedItem, value);
    }

    private CellPosition? _selectedCell;
    public CellPosition? SelectedCell
    {
        get => _selectedCell;
        set
        {
            Set(ref _selectedCell, value);
            OnPropertyChanged(nameof(SelectedCellText));
        }
    }

    public string SelectedCellText => SelectedCell == null
        ? "Chưa chọn ô"
        : $"Hàng {SelectedCell.Row + 1}, Cột {SelectedCell.Column + 1}";

    // ── Commands ─────────────────────────────────────────────────────
    public ICommand GenerateCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand AddRowCommand { get; }

    // ─────────────────────────────────────────────────────────────────
    // Constructor
    // ─────────────────────────────────────────────────────────────────

    public MainViewModel()
    {
        GenerateCommand = new RelayCommand(_ => GenerateData(RowCount));
        ClearCommand = new RelayCommand(_ => SalesData.Clear());
        AddRowCommand = new RelayCommand(_ => AddRandomRow());

        BuildColumns();
        GenerateData(RowCount);
    }

    // ─────────────────────────────────────────────────────────────────
    // Column definitions
    // ─────────────────────────────────────────────────────────────────

    private void BuildColumns()
    {
        Columns.Clear();
        Columns.Add(new MergedGridColumn { Header = "Khu Vực", PropertyName = "Region", Width = 110 });
        Columns.Add(new MergedGridColumn { Header = "Vùng", PropertyName = "Zone", Width = 90 });
        Columns.Add(new MergedGridColumn { Header = "Quý", PropertyName = "Quarter", Width = 85 });
        Columns.Add(new MergedGridColumn { Header = "Sản Phẩm", PropertyName = "Product", Width = 140 });
        Columns.Add(new MergedGridColumn
        {
            Header = "Doanh Thu (tr.đ)",
            PropertyName = "Revenue",
            Width = 140,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Right,
        });
        Columns.Add(new MergedGridColumn
        {
            Header = "SL Bán",
            PropertyName = "Units",
            Width = 80,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Right,
        });
        Columns.Add(new MergedGridColumn
        {
            Header = "Tăng Trưởng",
            PropertyName = "Growth",
            Width = 110,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center,
        });
        Columns.Add(new MergedGridColumn
        {
            Header = "Đánh Giá",
            PropertyName = "Status",
            Width = 100,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center,
        });
    }

    // ─────────────────────────────────────────────────────────────────
    // Data generation
    // ─────────────────────────────────────────────────────────────────

    private static readonly string[] Regions = { "Miền Bắc", "Miền Trung", "Miền Nam", "Tây Nguyên", "Đông Nam Bộ" };
    private static readonly string[] Quarters = { "Q1/2024", "Q2/2024", "Q3/2024", "Q4/2024", "Q1/2025", "Q2/2025", "Q3/2025", "Q4/2025" };
    private static readonly string[] Products = { "Laptop Pro", "Tablet X", "Phone Ultra", "Monitor 4K", "Keyboard RGB", "Mouse Pro", "Headset 7.1", "Webcam HD" };

    // Zone belongs to region
    private static string GetZone(string region, Random rng) => region switch
    {
        "Miền Bắc" => rng.Next(2) == 0 ? "Hà Nội" : "Hải Phòng",
        "Miền Trung" => rng.Next(2) == 0 ? "Đà Nẵng" : "Huế",
        "Tây Nguyên" => rng.Next(2) == 0 ? "Đà Lạt" : "Buôn Ma Thuột",
        "Đông Nam Bộ" => rng.Next(2) == 0 ? "Bình Dương" : "Đồng Nai",
        _ => rng.Next(2) == 0 ? "TP.HCM" : "Cần Thơ",
    };

    public void GenerateData(int count)
    {
        SalesData.Clear();
        var rng = new Random(2024);

        // Tạo zone cố định theo từng region để merge đẹp
        var zoneByRegion = Regions.ToDictionary(r => r, r => GetZone(r, rng));

        // Duyệt tuần tự Region → Zone → Quarter → Product, lặp lại khi hết
        int regionIdx = 0;
        int quarterIdx = 0;
        int productIdx = 0;

        for (int i = 0; i < count; i++)
        {
            var region = Regions[regionIdx];
            var zone = zoneByRegion[region];
            var quarter = Quarters[quarterIdx];
            var product = Products[productIdx];

            var rev = Math.Round((decimal)(rng.Next(500, 9000) + rng.NextDouble()), 1);
            var units = rng.Next(50, 2000);
            var growth = rng.Next(-30, 70);
            var status = growth >= 20 ? "⭐ Xuất sắc"
                       : growth >= 5 ? "✅ Tốt"
                       : growth >= 0 ? "🔵 Ổn định"
                       : "🔴 Sụt giảm";

            SalesData.Add(new SalesItem
            {
                Region = region,
                Zone = zone,
                Quarter = quarter,
                Product = product,
                Revenue = rev,
                Units = units,
                Growth = $"{(growth >= 0 ? "▲" : "▼")} {Math.Abs(growth)}%",
                Status = status,
            });

            // Tăng chỉ số theo thứ tự: Product → Quarter → Region (tạo nhóm merge đẹp)
            productIdx++;
            if (productIdx >= Products.Length)
            {
                productIdx = 0;
                quarterIdx++;
                if (quarterIdx >= Quarters.Length)
                {
                    quarterIdx = 0;
                    regionIdx = (regionIdx + 1) % Regions.Length;
                    // Đổi zone khi hết vòng region
                    zoneByRegion[Regions[regionIdx]] = GetZone(Regions[regionIdx], rng);
                }
            }
        }

        OnPropertyChanged(nameof(SalesData));
    }

    private void AddRandomRow()
    {
        var rng = new Random();
        var region = Regions[rng.Next(Regions.Length)];
        var growth = rng.Next(-20, 50);
        SalesData.Add(new SalesItem
        {
            Region = region,
            Zone = GetZone(region, rng),
            Quarter = Quarters[rng.Next(Quarters.Length)],
            Product = Products[rng.Next(Products.Length)],
            Revenue = Math.Round((decimal)(rng.Next(100, 9000) + rng.NextDouble()), 1),
            Units = rng.Next(50, 2000),
            Growth = $"{(growth >= 0 ? "▲" : "▼")} {Math.Abs(growth)}%",
            Status = growth >= 20 ? "⭐ Xuất sắc" : growth >= 5 ? "✅ Tốt" : growth >= 0 ? "🔵 Ổn định" : "🔴 Sụt giảm",
        });
    }

    // ─────────────────────────────────────────────────────────────────
    // IMergeCellProvider  —  vertical + horizontal merge logic
    // ─────────────────────────────────────────────────────────────────

    public IEnumerable<CellMergeRange> GetMergeRanges(IList<object> items)
    {
        var result = new List<CellMergeRange>();

        if (items.Count == 0) return result;

        var rows = items.Cast<SalesItem>().ToList();

        // ── Column 0: merge by Region ─────────────────────────────────
        MergeConsecutive(rows, 0, r => r.Region, result);

        // ── Column 1: merge by Region+Zone ───────────────────────────
        MergeConsecutive(rows, 1, r => r.Region + "|" + r.Zone, result);

        // ── Column 2: merge by Region+Zone+Quarter ────────────────────
        MergeConsecutive(rows, 2, r => r.Region + "|" + r.Zone + "|" + r.Quarter, result);

        return result;
    }

    /// <summary>
    /// Generic helper: find consecutive rows with the same key and emit a CellMergeRange.
    /// </summary>
    private static void MergeConsecutive(
        IList<SalesItem> rows,
        int col,
        Func<SalesItem, string> keySelector,
        List<CellMergeRange> result)
    {
        int i = 0;
        while (i < rows.Count)
        {
            string key = keySelector(rows[i]);
            int j = i + 1;
            while (j < rows.Count && keySelector(rows[j]) == key) j++;

            int span = j - i;
            if (span > 1)
                result.Add(new CellMergeRange { Row = i, Column = col, RowSpan = span, ColumnSpan = 1 });

            i = j;
        }
    }
}

// ─────────────────────────────────────────────────────────────────────
// Simple RelayCommand
// ─────────────────────────────────────────────────────────────────────

public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => System.Windows.Input.CommandManager.RequerySuggested += value;
        remove => System.Windows.Input.CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
}

// ──────────────────────────────────────────────────────────────────────────────
// StartsWithArrowUpConverter
//   Returns true when the string value starts with "▲" (upward growth).
//   Used in GrowthTemplate DataTrigger to colour the text green.
//
//   Exposed as a static Instance so XAML can reference it as
//   {x:Static grid:StartsWithArrowUpConverter.Instance}
//   (avoids declaring it in Window.Resources — keeps XAML concise).
// ──────────────────────────────────────────────────────────────────────────────
public sealed class StartsWithArrowUpConverter : IValueConverter
{
    public static readonly StartsWithArrowUpConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string s && s.StartsWith("▲");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

// ──────────────────────────────────────────────────────────────────────────────
// StartsWithArrowDownConverter
//   Returns true when the string value starts with "▼" (downward growth).
//   Used in GrowthTemplate DataTrigger to colour the text red.
// ──────────────────────────────────────────────────────────────────────────────
public sealed class StartsWithArrowDownConverter : IValueConverter
{
    public static readonly StartsWithArrowDownConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string s && s.StartsWith("▼");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

// ──────────────────────────────────────────────────────────────────────────────
// StatusColorConverter
//   Maps a Status string (containing emoji + Vietnamese text) to a short
//   category key used by DataTriggers in StatusTemplate.
//
//   Returns: "excellent" | "good" | "stable" | "decline" | ""
// ──────────────────────────────────────────────────────────────────────────────
public sealed class StatusColorConverter : IValueConverter
{
    public static readonly StatusColorConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string s) return "";
        if (s.Contains("Xuất sắc")) return "excellent";
        if (s.Contains("Tốt")) return "good";
        if (s.Contains("Ổn định")) return "stable";
        if (s.Contains("Sụt giảm")) return "decline";
        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

// ──────────────────────────────────────────────────────────────────────────────
// NullToVisibilityConverter
//   Visible when value is NOT null; Collapsed when null.
//   Used in the status bar to show the selected-item detail panel.
// ──────────────────────────────────────────────────────────────────────────────
public sealed class NullToVisibilityConverter : IValueConverter
{
    public static readonly NullToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}