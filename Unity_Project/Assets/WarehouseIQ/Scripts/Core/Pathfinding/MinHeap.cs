using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Binary min-heap priority queue. Unity's .NET profile has no built-in PriorityQueue,
    /// so this small implementation is used by A*'s open set.
    /// Push and Pop are O(log n); Peek is O(1).
    ///
    /// Ties on priority are broken by insertion order (FIFO), which keeps the pathfinder
    /// deterministic: the same inputs always give the same path.
    /// </summary>
    public sealed class MinHeap<T>
    {
        private struct Entry
        {
            public T Item;
            public int Priority;
            public int Secondary;   // second key, e.g. the heuristic h, to prefer nodes closer to the goal
            public long Sequence;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private long sequenceCounter;

        public int Count => entries.Count;

        public void Clear()
        {
            entries.Clear();
            sequenceCounter = 0;
        }

        public void Push(T item, int priority, int secondary = 0)
        {
            entries.Add(new Entry { Item = item, Priority = priority, Secondary = secondary, Sequence = sequenceCounter++ });
            SiftUp(entries.Count - 1);
        }

        public T Pop()
        {
            if (entries.Count == 0) throw new InvalidOperationException("Heap is empty.");
            T top = entries[0].Item;
            int last = entries.Count - 1;
            entries[0] = entries[last];
            entries.RemoveAt(last);
            if (entries.Count > 0) SiftDown(0);
            return top;
        }

        public T Peek()
        {
            if (entries.Count == 0) throw new InvalidOperationException("Heap is empty.");
            return entries[0].Item;
        }

        private bool Less(int a, int b)
        {
            Entry ea = entries[a], eb = entries[b];
            if (ea.Priority != eb.Priority) return ea.Priority < eb.Priority;
            if (ea.Secondary != eb.Secondary) return ea.Secondary < eb.Secondary;
            return ea.Sequence < eb.Sequence;
        }

        private void SiftUp(int i)
        {
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!Less(i, parent)) break;
                Swap(i, parent);
                i = parent;
            }
        }

        private void SiftDown(int i)
        {
            int n = entries.Count;
            while (true)
            {
                int left = 2 * i + 1, right = left + 1, smallest = i;
                if (left < n && Less(left, smallest)) smallest = left;
                if (right < n && Less(right, smallest)) smallest = right;
                if (smallest == i) break;
                Swap(i, smallest);
                i = smallest;
            }
        }

        private void Swap(int a, int b)
        {
            Entry tmp = entries[a];
            entries[a] = entries[b];
            entries[b] = tmp;
        }
    }
}
