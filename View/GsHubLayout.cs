#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace GsPlugin.View {
    /// <summary>Equal columns, as many as fit, so the dashboard uses a wide window and still works in a narrow one.</summary>
    internal sealed class HubGrid : Panel {
        private readonly List<Rect> _slots = [];

        public double MinItemWidth { get; set; } = 150;
        public double Gap { get; set; } = 16;
        public double RowGap { get; set; } = 16;

        /// <summary>Items beyond these rows are left out. 0 is no limit.</summary>
        public int MaxRows { get; set; }

        /// <summary>Widens the columns when there are fewer items than would fit in a row.</summary>
        public bool Fills { get; set; }

        /// <summary>Puts each item into the shortest column instead of lining up rows.</summary>
        public bool Packs { get; set; }

        protected override Size MeasureOverride(Size availableSize) {
            _slots.Clear();
            var count = InternalChildren.Count;
            if (count == 0) {
                return default;
            }

            var width = double.IsInfinity(availableSize.Width) ? (MinItemWidth + Gap) * count : availableSize.Width;
            var columns = Math.Max(1, (int)((width + Gap) / (MinItemWidth + Gap)));
            if (Fills) {
                // 4 + 2 looks unfinished next to 3 + 3.
                columns = Math.Min(columns, count);
                while (!Packs && columns > 2 && count % columns != 0 && count % columns < columns - 1) {
                    columns--;
                }
            }

            var itemWidth = Math.Max(0, (width - ((columns - 1) * Gap)) / columns);
            var bottoms = new double[columns];
            for (var start = 0; start < count; start += columns) {
                var isShown = MaxRows == 0 || start / columns < MaxRows;
                var row = InternalChildren.Cast<UIElement>().Skip(start).Take(columns).ToList();
                foreach (var child in row) {
                    child.IsEnabled = isShown;
                    child.Measure(isShown ? new Size(itemWidth, double.PositiveInfinity) : default);
                }

                if (!isShown) {
                    _slots.AddRange(row.Select(_ => default(Rect)));
                    continue;
                }

                var top = bottoms.Max();
                var height = row.Max(c => c.DesiredSize.Height);
                for (var i = 0; i < row.Count; i++) {
                    var column = Packs ? Array.IndexOf(bottoms, bottoms.Min()) : i;
                    var slot = new Rect(column * (itemWidth + Gap), Packs ? bottoms[column] : top, itemWidth, Packs ? row[i].DesiredSize.Height : height);
                    _slots.Add(slot);
                    bottoms[column] = slot.Bottom + RowGap;
                }
            }

            return new Size(width, Math.Max(0, bottoms.Max() - RowGap));
        }

        protected override Size ArrangeOverride(Size finalSize) {
            for (var i = 0; i < _slots.Count; i++) {
                InternalChildren[i].Arrange(_slots[i]);
            }

            return finalSize;
        }
    }

    /// <summary>Gives a game cover its 3:4 shape at any width.</summary>
    internal sealed class HubCoverFrame : Decorator {
        protected override Size MeasureOverride(Size constraint) {
            var width = double.IsInfinity(constraint.Width) ? 132 : constraint.Width;
            var size = new Size(width, width * 4 / 3);
            Child?.Measure(size);
            return size;
        }
    }
}
