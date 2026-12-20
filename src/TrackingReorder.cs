using System;
using System.Collections.Generic;

namespace WorkReminder
{
    /// <summary>Pure ordering math shared by the tracking board, persistence layer and tests.</summary>
    public static class TrackingReorder
    {
        /// <summary>Vertical pointer travel needed before a card-body press becomes a reorder drag.</summary>
        public const int DragThreshold = 5;

        public static bool CrossedDragThreshold(int startY, int currentY)
        {
            return Math.Abs(currentY - startY) >= DragThreshold;
        }

        /// <summary>Map a pointer Y coordinate inside the clipped board to an active-row index.</summary>
        public static int TargetIndex(int pointerY, int viewportTop, int scroll, int rowHeight, int rowGap, int activeCount)
        {
            if (activeCount <= 0) return -1;
            int stride = rowHeight + Math.Max(0, rowGap);
            if (stride <= 0) return 0;
            double relative = pointerY - (viewportTop - scroll);
            int index = (int)Math.Floor(relative / (double)stride);
            if (index < 0) index = 0;
            if (index >= activeCount) index = activeCount - 1;
            return index;
        }

        /// <summary>Return a new id list after moving one row; the source list is left untouched.</summary>
        public static List<string> MoveId(List<string> ids, int fromIndex, int toIndex)
        {
            List<string> result = new List<string>();
            if (ids == null) return result;
            result.AddRange(ids);
            if (fromIndex < 0 || fromIndex >= result.Count) return result;
            if (toIndex < 0) toIndex = 0;
            if (toIndex >= result.Count) toIndex = result.Count - 1;
            if (fromIndex == toIndex) return result;
            string moved = result[fromIndex];
            result.RemoveAt(fromIndex);
            result.Insert(toIndex, moved);
            return result;
        }

        /// <summary>Put a new or reopened active task at the top without disturbing manual order.</summary>
        public static int NextOrderForNew(AppData data)
        {
            if (data == null || data.Items == null) return 0;
            int min = int.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (item == null || !item.Ongoing || item.TrackingProgress >= 100) continue;
                if (item.TrackingOrder < min) min = item.TrackingOrder;
            }
            if (min == int.MaxValue) return 0;
            if (min == int.MinValue) return int.MinValue;
            return min - 1;
        }

        /// <summary>
        /// Assign dense manual positions to active ongoing tasks in the given order.
        /// Completed and non-recurring tasks are never touched. Unlisted active tasks are
        /// appended after the listed ones; duplicate/empty ids are ignored.
        /// </summary>
        public static bool AssignOrders(AppData data, List<string> orderedIds)
        {
            if (data == null || data.Items == null || orderedIds == null || orderedIds.Count == 0) return false;
            Dictionary<string, int> desired = new Dictionary<string, int>();
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                if (!string.IsNullOrEmpty(id) && !desired.ContainsKey(id)) desired[id] = desired.Count;
            }
            if (desired.Count == 0) return false;
            bool changed = false;
            int extra = 0;
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (item == null || !item.Ongoing || item.TrackingProgress >= 100) continue;
                int wanted;
                if (!desired.TryGetValue(item.Id ?? "", out wanted)) wanted = desired.Count + extra++;
                if (item.TrackingOrder != wanted)
                {
                    item.TrackingOrder = wanted;
                    changed = true;
                }
            }
            return changed;
        }
    }
}
