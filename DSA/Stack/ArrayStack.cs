using System;

namespace SmogShield_Pakistan.DSA.Stack
{
    /// <summary>
    /// Array-backed LIFO stack. Push / Pop / Peek are O(1) (Push is amortised O(1) because the array doubles).
    /// </summary>
    public sealed class ArrayStack<T>
    {
        private T[] _items = new T[16];
        private int _count;

        public int Count => _count;
        public bool IsEmpty => _count == 0;

        public void Push(T item)
        {
            if (_count == _items.Length)
                Array.Resize(ref _items, _items.Length * 2);

            _items[_count++] = item;
        }

        public T? Pop()
        {
            if (_count == 0) return default;

            T value = _items[--_count];
            _items[_count] = default!;   // release the reference so it can be garbage collected
            return value;
        }

        public T? Peek() => _count == 0 ? default : _items[_count - 1];

        public void Clear()
        {
            Array.Clear(_items, 0, _count);
            _count = 0;
        }
    }
}
