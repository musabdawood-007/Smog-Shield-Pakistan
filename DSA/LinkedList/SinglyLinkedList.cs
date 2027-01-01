using System;
using System.Collections;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.LinkedList
{
    public sealed class SinglyLinkedList<T> : IEnumerable<T>
    {
        private sealed class Node
        {
            public T Value;
            public Node? Next;
            public Node(T value) => Value = value;
        }

        private Node? _head;
        private Node? _tail;

        public int Count { get; private set; }

        public void Add(T value)
        {
            var node = new Node(value);
            if (_tail is null)
            {
                _head = node;
                _tail = node;
            }
            else
            {
                _tail.Next = node;
                _tail = node;
            }
            Count++;
        }

        public void AddRange(IEnumerable<T> values)
        {
            foreach (T value in values) Add(value);
        }

        public void Clear()
        {
            _head = null;
            _tail = null;
            Count = 0;
        }

        public T? FirstOrDefault(Func<T, bool> predicate)
        {
            for (var node = _head; node is not null; node = node.Next)
                if (predicate(node.Value))
                    return node.Value;
            return default;
        }

        public IEnumerable<T> Traverse()
        {
            for (var node = _head; node is not null; node = node.Next)
                yield return node.Value;
        }

        public IEnumerator<T> GetEnumerator() => Traverse().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
