using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace OrarStudio.UI;

/// <summary>
/// Panoul tabelului „Toate grupele / profesorii / auditoriile": celule de mărime fixă, așezate pe rânduri
/// (elementul i → rândul i / Columns, coloana i % Columns). Este <b>virtualizat</b>: se creează doar celulele
/// care se văd pe ecran (plus un rând / o coloană de rezervă), așa că tabelul se deschide și se derulează repede
/// oricâte grupe sau profesori ar avea facultatea. Derularea (orizontală și verticală) este în pixeli.
/// </summary>
public sealed class MatrixPanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(MatrixPanel), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty CellWidthProperty = DependencyProperty.Register(
        nameof(CellWidth), typeof(double), typeof(MatrixPanel), new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty CellHeightProperty = DependencyProperty.Register(
        nameof(CellHeight), typeof(double), typeof(MatrixPanel), new FrameworkPropertyMetadata(72.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Numărul de coloane (grupe / profesori / auditorii).</summary>
    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public double CellWidth
    {
        get => (double)GetValue(CellWidthProperty);
        set => SetValue(CellWidthProperty, value);
    }

    public double CellHeight
    {
        get => (double)GetValue(CellHeightProperty);
        set => SetValue(CellHeightProperty, value);
    }

    private Size _extent;
    private Size _viewport;
    private Point _offset;

    private int ColumnCount => Math.Max(1, Columns);
    private double W => CellWidth > 0 ? CellWidth : 1;
    private double H => CellHeight > 0 ? CellHeight : 1;

    protected override Size MeasureOverride(Size availableSize)
    {
        // InternalChildren se citește înaintea generatorului (altfel generatorul poate fi încă null)
        var children = InternalChildren;
        var generator = ItemContainerGenerator;
        int count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        int cols = ColumnCount;
        int rows = (count + cols - 1) / cols;

        var extent = new Size(cols * W, rows * H);
        var viewport = new Size(double.IsInfinity(availableSize.Width) ? extent.Width : availableSize.Width,
                                double.IsInfinity(availableSize.Height) ? extent.Height : availableSize.Height);
        if (extent != _extent || viewport != _viewport)
        {
            _extent = extent;
            _viewport = viewport;
            _offset = new Point(Clamp(_offset.X, _extent.Width, _viewport.Width), Clamp(_offset.Y, _extent.Height, _viewport.Height));
            ScrollOwner?.InvalidateScrollInfo();
        }

        if (count == 0 || generator == null)
        {
            if (children.Count > 0) RemoveAll(generator);
            return viewport;
        }

        // ce se vede: rândurile și coloanele din fereastră, cu câte una de rezervă (derularea pare continuă)
        int firstCol = Math.Max(0, (int)Math.Floor(_offset.X / W) - 1);
        int lastCol = Math.Min(cols - 1, (int)Math.Ceiling((_offset.X + _viewport.Width) / W));
        int firstRow = Math.Max(0, (int)Math.Floor(_offset.Y / H) - 1);
        int lastRow = Math.Min(rows - 1, (int)Math.Ceiling((_offset.Y + _viewport.Height) / H));

        // 1) se scot celulele ieșite din fereastră
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            int row = index / cols, col = index % cols;
            if (index >= 0 && index < count && row >= firstRow && row <= lastRow && col >= firstCol && col <= lastCol) continue;
            generator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }

        // 2) se creează celulele intrate în fereastră (rând cu rând, în ordinea elementelor)
        var cellSize = new Size(W, H);
        for (int row = firstRow; row <= lastRow; row++)
        {
            int first = row * cols + firstCol;
            int last = Math.Min(count - 1, row * cols + lastCol);
            if (first > last) continue;
            var start = generator.GeneratorPositionFromIndex(first);
            int childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
            using (generator.StartAt(start, GeneratorDirection.Forward, true))
            {
                for (int index = first; index <= last; index++, childIndex++)
                {
                    if (generator.GenerateNext(out bool isNew) is not UIElement child) continue;
                    if (isNew)
                    {
                        if (childIndex >= children.Count) AddInternalChild(child);
                        else InsertInternalChild(childIndex, child);
                        generator.PrepareItemContainer(child);
                    }
                    child.Measure(cellSize);
                }
            }
        }
        return viewport;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = InternalChildren;
        var generator = ItemContainerGenerator;
        if (generator == null) return finalSize;
        int cols = ColumnCount;
        for (int i = 0; i < children.Count; i++)
        {
            int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            if (index < 0) continue;
            int row = index / cols, col = index % cols;
            children[i].Arrange(new Rect(col * W - _offset.X, row * H - _offset.Y, W, H));
        }
        return finalSize;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Move:
                if (args.ItemUICount > 0) RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                break;
        }
        base.OnItemsChanged(sender, args);
    }

    private void RemoveAll(IItemContainerGenerator? generator)
    {
        if (generator != null && InternalChildren.Count > 0) generator.RemoveAll();
        RemoveInternalChildRange(0, InternalChildren.Count);
    }

    private static double Clamp(double offset, double extent, double viewport) =>
        Math.Max(0, Math.Min(offset, Math.Max(0, extent - viewport)));

    // ───────────────────────── IScrollInfo (derulare în pixeli) ─────────────────────────

    private const double Line = 24;
    private static double Wheel => SystemParameters.WheelScrollLines > 0 ? SystemParameters.WheelScrollLines * 16 : 48;

    public bool CanVerticallyScroll { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => _offset.X;
    public double VerticalOffset => _offset.Y;
    public ScrollViewer? ScrollOwner { get; set; }

    public void LineUp() => SetVerticalOffset(_offset.Y - Line);
    public void LineDown() => SetVerticalOffset(_offset.Y + Line);
    public void LineLeft() => SetHorizontalOffset(_offset.X - Line);
    public void LineRight() => SetHorizontalOffset(_offset.X + Line);
    public void PageUp() => SetVerticalOffset(_offset.Y - _viewport.Height);
    public void PageDown() => SetVerticalOffset(_offset.Y + _viewport.Height);
    public void PageLeft() => SetHorizontalOffset(_offset.X - _viewport.Width);
    public void PageRight() => SetHorizontalOffset(_offset.X + _viewport.Width);
    public void MouseWheelUp() => SetVerticalOffset(_offset.Y - Wheel);
    public void MouseWheelDown() => SetVerticalOffset(_offset.Y + Wheel);
    public void MouseWheelLeft() => SetHorizontalOffset(_offset.X - Wheel);
    public void MouseWheelRight() => SetHorizontalOffset(_offset.X + Wheel);

    public void SetHorizontalOffset(double offset)
    {
        offset = Clamp(offset, _extent.Width, _viewport.Width);
        if (Math.Abs(offset - _offset.X) < 0.01) return;
        _offset.X = offset;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    public void SetVerticalOffset(double offset)
    {
        offset = Clamp(offset, _extent.Height, _viewport.Height);
        if (Math.Abs(offset - _offset.Y) < 0.01) return;
        _offset.Y = offset;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    /// <summary>Aduce în fereastră un element din celulă (ex. la focalizare); derularea minimă necesară.</summary>
    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (rectangle.IsEmpty || visual == null || ReferenceEquals(visual, this) || !IsAncestorOf(visual)) return Rect.Empty;
        var bounds = visual.TransformToAncestor(this).TransformBounds(rectangle);
        double oldX = _offset.X, oldY = _offset.Y;
        double x = oldX, y = oldY;
        if (bounds.Left < 0) x += bounds.Left;
        else if (bounds.Right > _viewport.Width) x += Math.Min(bounds.Right - _viewport.Width, bounds.Left);
        if (bounds.Top < 0) y += bounds.Top;
        else if (bounds.Bottom > _viewport.Height) y += Math.Min(bounds.Bottom - _viewport.Height, bounds.Top);
        SetHorizontalOffset(x);
        SetVerticalOffset(y);
        bounds.Offset(oldX - _offset.X, oldY - _offset.Y);
        return bounds;
    }
}
