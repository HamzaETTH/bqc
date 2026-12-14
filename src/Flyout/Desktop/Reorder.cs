using System.Windows.Input;

namespace Bqc;

public partial class Flyout
{
    private bool dragging;

    private void MoveDevice(string address, int target)
    {
        var previous = options;
        options = options with { Order = DeviceOrder.Move(devices, options.Order, address, target) };
        if (!Persist()) { options = previous; return; }
        Rows.ItemsSource = devices = DeviceOrder.Sort(devices, options.Order);
    }

    private void EnableReorder(ItemsControl list)
    {
        Point start = default;
        int from = -1;
        int Index(object source)
        {
            if (source is not DependencyObject node) return -1;
            var row = ItemsControl.ContainerFromElement(list, node);
            return row == null ? -1 : list.ItemContainerGenerator.IndexFromContainer(row);
        }

        list.AllowDrop = true;
        list.PreviewMouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(list);
            from = Index(e.OriginalSource);
        };
        list.PreviewMouseLeftButtonUp += (_, _) => from = -1;
        list.PreviewMouseMove += (_, e) =>
        {
            if (from < 0 || dragging || e.LeftButton != MouseButtonState.Pressed || busy) return;
            var delta = e.GetPosition(list) - start;
            if (Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            e.Handled = true;
            dragging = true;
            Mouse.Capture(null); // Cancel the device button click before starting the drag.
            try
            {
                var data = new DataObject("BQC.Row", list.Name);
                DragDrop.DoDragDrop(list, data, DragDropEffects.Move);
            }
            finally { dragging = false; from = -1; }
        };
        list.DragOver += (_, e) =>
        {
            e.Effects = dragging && from >= 0 && Index(e.OriginalSource) >= 0 ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        list.Drop += (_, e) =>
        {
            e.Handled = true;
            var to = Index(e.OriginalSource);
            if (!dragging || from < 0 || from >= list.Items.Count || to < 0 || from == to) return;
            if (list == Rows) MoveDevice(devices[from].Address, to);
            else if (list is ListBox box)
            {
                box.SelectedIndex = from;
                Move(box, to - from);
                Status.Text = "Save rules to apply changes.";
            }
        };
    }
}
