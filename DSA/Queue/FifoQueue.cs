using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Queue
{
    public class FifoQueue<T>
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

        public void Enqueue(T item)
        {
            var node = new Node(item);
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

        public T? Dequeue()
        {
            if (_head is null) return default;

            T value = _head.Value;
            _head = _head.Next;
            if (_head is null) _tail = null;
            Count--;
            return value;
        }

        public T? Peek()
        {
            return _head is null ? default : _head.Value;
        }

        public void Clear()
        {
            _head = null;
            _tail = null;
            Count = 0;
        }

        public List<T> Drain()
        {
            var result = new List<T>();
            while (_head is not null) result.Add(Dequeue()!);
            return result;
        }

        public List<T> ToList()
        {
            var result = new List<T>(Count);
            for (var node = _head; node is not null; node = node.Next)
                result.Add(node.Value);
            return result;
        }
    }
}
