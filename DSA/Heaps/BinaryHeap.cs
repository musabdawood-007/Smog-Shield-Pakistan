using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Heaps
{
    /// <summary>
    /// Binary Heap stored in an array (parent of i = (i-1)/2, children = 2i+1 and 2i+2).
    /// The root is the item that compares SMALLEST with the supplied comparison, so passing a reversed
    /// comparison gives a max-heap / priority queue. Push and Pop are O(log n), Peek is O(1).
    /// </summary>
    public sealed class BinaryHeap<T>
    {
        private T[] _items = new T[16];
        private readonly Comparison<T> _compare;

        public int Count { get; private set; }
        public bool IsEmpty => Count == 0;

        public BinaryHeap(Comparison<T> comparison)
        {
            _compare = comparison ?? throw new ArgumentNullException(nameof(comparison));
        }

        public void Push(T item)
        {
            if (Count == _items.Length)
                Array.Resize(ref _items, _items.Length * 2);

            _items[Count] = item;
            SiftUp(Count);
            Count++;
        }

        public T? Peek() => Count == 0 ? default : _items[0];

        public T? Pop()
        {
            if (Count == 0) return default;

            T root = _items[0];
            Count--;
            _items[0] = _items[Count];
            _items[Count] = default!;
            if (Count > 0) SiftDown(0);
            return root;
        }

        /// <summary>Replaces the root with <paramref name="item"/> and restores the heap (cheaper than Pop + Push).</summary>
        public void ReplaceRoot(T item)
        {
            if (Count == 0)
            {
                Push(item);
                return;
            }
            _items[0] = item;
            SiftDown(0);
        }

        /// <summary>Copy of the heap array in storage (level) order: index 0 is the root, children of i are 2i+1 and 2i+2.</summary>
        public T[] ToArray()
        {
            var copy = new T[Count];
            Array.Copy(_items, copy, Count);
            return copy;
        }

        public void Clear()
        {
            Array.Clear(_items, 0, Count);
            Count = 0;
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) / 2;
                if (_compare(_items[index], _items[parent]) >= 0) break;
                Swap(index, parent);
                index = parent;
            }
        }

        private void SiftDown(int index)
        {
            while (true)
            {
                int left = 2 * index + 1;
                int right = left + 1;
                int smallest = index;

                if (left < Count && _compare(_items[left], _items[smallest]) < 0) smallest = left;
                if (right < Count && _compare(_items[right], _items[smallest]) < 0) smallest = right;
                if (smallest == index) return;

                Swap(index, smallest);
                index = smallest;
            }
        }

        private void Swap(int i, int j)
        {
            T tmp = _items[i];
            _items[i] = _items[j];
            _items[j] = tmp;
        }
    }

    /// <summary>Selection helpers built on the heap.</summary>
    public static class HeapSelect
    {
        /// <summary>
        /// Returns the <paramref name="k"/> items with the highest key, best first, in O(n log k) time.
        /// Equal keys keep their original order (same result as a stable descending sort + Take(k)).
        /// </summary>
        public static List<T> TopK<T>(IEnumerable<T> source, int k, Func<T, double> key)
        {
            var result = new List<T>();
            if (k <= 0) return result;

            // Root = the WORST of the current best-k, so it is the one that gets evicted.
            var heap = new BinaryHeap<(T Item, double Key, int Index)>(WorseFirst<T>);

            int index = 0;
            foreach (T item in source)
            {
                var entry = (Item: item, Key: key(item), Index: index++);

                if (heap.Count < k)
                {
                    heap.Push(entry);
                }
                else if (WorseFirst<T>(heap.Peek(), entry) < 0)
                {
                    heap.ReplaceRoot(entry);
                }
            }

            while (!heap.IsEmpty) result.Add(heap.Pop().Item);   // worst ... best
            result.Reverse();                                      // best ... worst
            return result;
        }

        // Negative when a is a worse candidate than b (lower key, or equal key but later in the input).
        private static int WorseFirst<T>((T Item, double Key, int Index) a, (T Item, double Key, int Index) b)
        {
            int byKey = a.Key.CompareTo(b.Key);
            if (byKey != 0) return byKey;
            return b.Index.CompareTo(a.Index);
        }
    }
}
