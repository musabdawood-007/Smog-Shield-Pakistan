using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace SmogShield_Pakistan.DSA.Hashing
{
    /// <summary>
    /// Hash Table with separate chaining (each bucket is a singly linked chain of entries).
    /// Average O(1) Put / Get / Remove. The bucket array doubles when the load factor passes 0.75.
    /// </summary>
    public sealed class HashTable<TKey, TValue> where TKey : notnull
    {
        private sealed class Entry
        {
            public TKey Key;
            public TValue Value;
            public Entry? Next;

            public Entry(TKey key, TValue value, Entry? next)
            {
                Key = key;
                Value = value;
                Next = next;
            }
        }

        private const double MaxLoadFactor = 0.75;

        private readonly IEqualityComparer<TKey> _comparer;
        private Entry?[] _buckets;

        public int Count { get; private set; }

        public HashTable(IEqualityComparer<TKey>? comparer = null, int capacity = 16)
        {
            _comparer = comparer ?? EqualityComparer<TKey>.Default;
            _buckets = new Entry?[Math.Max(4, capacity)];
        }

        private int IndexFor(TKey key, int bucketCount) =>
            (_comparer.GetHashCode(key) & 0x7FFFFFFF) % bucketCount;

        /// <summary>Inserts a new key or overwrites the value of an existing key.</summary>
        public void Put(TKey key, TValue value)
        {
            int index = IndexFor(key, _buckets.Length);

            for (var e = _buckets[index]; e is not null; e = e.Next)
            {
                if (_comparer.Equals(e.Key, key))
                {
                    e.Value = value;
                    return;
                }
            }

            _buckets[index] = new Entry(key, value, _buckets[index]);
            Count++;

            if (Count > _buckets.Length * MaxLoadFactor) Resize();
        }

        public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
        {
            for (var e = _buckets[IndexFor(key, _buckets.Length)]; e is not null; e = e.Next)
            {
                if (_comparer.Equals(e.Key, key))
                {
                    value = e.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }

        public bool ContainsKey(TKey key) => TryGetValue(key, out _);

        public bool Remove(TKey key)
        {
            int index = IndexFor(key, _buckets.Length);
            Entry? previous = null;

            for (var e = _buckets[index]; e is not null; previous = e, e = e.Next)
            {
                if (!_comparer.Equals(e.Key, key)) continue;

                if (previous is null) _buckets[index] = e.Next;
                else previous.Next = e.Next;
                Count--;
                return true;
            }
            return false;
        }

        public void Clear()
        {
            Array.Clear(_buckets, 0, _buckets.Length);
            Count = 0;
        }

        public IEnumerable<KeyValuePair<TKey, TValue>> Items()
        {
            foreach (var head in _buckets)
                for (var e = head; e is not null; e = e.Next)
                    yield return new KeyValuePair<TKey, TValue>(e.Key, e.Value);
        }

        private void Resize()
        {
            var bigger = new Entry?[_buckets.Length * 2];

            foreach (var head in _buckets)
            {
                var e = head;
                while (e is not null)
                {
                    var next = e.Next;
                    int index = IndexFor(e.Key, bigger.Length);
                    e.Next = bigger[index];
                    bigger[index] = e;
                    e = next;
                }
            }
            _buckets = bigger;
        }
    }
}
