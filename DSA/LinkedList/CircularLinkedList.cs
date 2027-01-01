using System;
using System.Collections;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.LinkedList
{
    public sealed class CircularLinkedList<T> : IEnumerable<T>
    {
        private sealed class Node
        {
            public T Value;
            public Node? Next;
            public Node(T value) => Value = value;
        }

        private Node? _tail;
        private Node? _cursor;

        public int Count { get; private set; }

        /// <summary>Item the cursor currently points at (default when the list is empty).</summary>
        public T? Current => _cursor is null ? default : _cursor.Value;

        /// <summary>
        /// Moves the cursor one step forward and returns the new current item.
        /// After the last item it wraps around to the first one - that is the whole point of a circular list.
        /// </summary>
        public T? Advance()
        {
            if (_cursor is null) return default;
            _cursor = _cursor.Next;
            return _cursor!.Value;
        }

        /// <summary>Puts the cursor back on the first item.</summary>
        public void ResetCursor() => _cursor = _tail?.Next;

        public void Add(T value)
        {
            var node = new Node(value);
            if (_tail is null)
            {
                node.Next = node;
                _cursor = node;
            }
            else
            {
                node.Next = _tail.Next;
                _tail.Next = node;
            }
            _tail = node;
            Count++;
        }

        public void AddRange(IEnumerable<T> values)
        {
            foreach (T value in values) Add(value);
        }

        public void Clear()
        {
            _tail = null;
            _cursor = null;
            Count = 0;
        }

        public T? FirstOrDefault(Func<T, bool> predicate)
        {
            if (_tail is null) return default;

            var head = _tail.Next;
            var node = head;
            for (int i = 0; i < Count; i++)
            {
                if (predicate(node!.Value)) return node.Value;
                node = node.Next;
            }
            return default;
        }

        public IEnumerable<T> Traverse()
        {
            if (_tail is null) yield break;

            var node = _tail.Next;
            for (int i = 0; i < Count; i++)
            {
                yield return node!.Value;
                node = node.Next;
            }
        }

        public IEnumerator<T> GetEnumerator() => Traverse().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
