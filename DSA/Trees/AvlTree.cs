using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using SmogShield_Pakistan.DSA.Stack;

namespace SmogShield_Pakistan.DSA.Trees
{
    /// <summary>
    /// Binary Search Tree that balances itself (AVL): after every insert the heights of the two subtrees of any
    /// node differ by at most 1 (fixed with left / right rotations), so the tree height stays O(log n) even when
    /// the data arrives already sorted.
    /// Insert / Min / Max / Find are O(log n). Range(low, high) is O(log n + k) for k results.
    /// Several values can share one key (they are kept in insertion order).
    /// </summary>
    public sealed class AvlTree<TKey, TValue>
    {
        private sealed class Node
        {
            public TKey Key;
            public List<TValue> Values = new();
            public Node? Left;
            public Node? Right;
            public int Height = 1;

            public Node(TKey key, TValue value)
            {
                Key = key;
                Values.Add(value);
            }
        }

        private readonly IComparer<TKey> _comparer;
        private Node? _root;

        /// <summary>Number of stored values (not number of distinct keys).</summary>
        public int Count { get; private set; }

        public int Height => HeightOf(_root);

        public AvlTree(IComparer<TKey>? comparer = null)
        {
            _comparer = comparer ?? Comparer<TKey>.Default;
        }

        public void Insert(TKey key, TValue value) => _root = Insert(_root, key, value);

        private Node Insert(Node? node, TKey key, TValue value)
        {
            if (node is null)
            {
                Count++;
                return new Node(key, value);
            }

            int cmp = _comparer.Compare(key, node.Key);
            if (cmp < 0) node.Left = Insert(node.Left, key, value);
            else if (cmp > 0) node.Right = Insert(node.Right, key, value);
            else
            {
                node.Values.Add(value);
                Count++;
                return node;
            }

            return Rebalance(node);
        }

        public bool TryGetMin([MaybeNullWhen(false)] out TValue value)
        {
            var node = _root;
            if (node is null) { value = default; return false; }
            while (node.Left is not null) node = node.Left;
            value = node.Values[0];
            return true;
        }

        public bool TryGetMax([MaybeNullWhen(false)] out TValue value)
        {
            var node = _root;
            if (node is null) { value = default; return false; }
            while (node.Right is not null) node = node.Right;
            value = node.Values[0];
            return true;
        }

        /// <summary>All values stored under exactly this key (empty when the key is absent).</summary>
        public IReadOnlyList<TValue> Find(TKey key)
        {
            var node = _root;
            while (node is not null)
            {
                int cmp = _comparer.Compare(key, node.Key);
                if (cmp == 0) return node.Values;
                node = cmp < 0 ? node.Left : node.Right;
            }
            return Array.Empty<TValue>();
        }

        /// <summary>Every value whose key is between low and high (inclusive), in ascending key order.</summary>
        public List<TValue> Range(TKey low, TKey high)
        {
            var result = new List<TValue>();
            CollectRange(_root, low, high, result);
            return result;
        }

        private void CollectRange(Node? node, TKey low, TKey high, List<TValue> result)
        {
            if (node is null) return;

            int toLow = _comparer.Compare(low, node.Key);
            int toHigh = _comparer.Compare(node.Key, high);

            if (toLow < 0) CollectRange(node.Left, low, high, result);
            if (toLow <= 0 && toHigh <= 0) result.AddRange(node.Values);
            if (toHigh < 0) CollectRange(node.Right, low, high, result);
        }

        /// <summary>In-order traversal (ascending keys) - iterative, using our own ArrayStack.</summary>
        public IEnumerable<KeyValuePair<TKey, TValue>> InOrder()
        {
            var stack = new ArrayStack<Node>();
            var current = _root;

            while (current is not null || !stack.IsEmpty)
            {
                while (current is not null)
                {
                    stack.Push(current);
                    current = current.Left;
                }

                current = stack.Pop()!;
                foreach (TValue value in current.Values)
                    yield return new KeyValuePair<TKey, TValue>(current.Key, value);
                current = current.Right;
            }
        }

        public void Clear()
        {
            _root = null;
            Count = 0;
        }

        private static int HeightOf(Node? node) => node?.Height ?? 0;

        private static void UpdateHeight(Node node) =>
            node.Height = 1 + Math.Max(HeightOf(node.Left), HeightOf(node.Right));

        private static Node RotateRight(Node y)
        {
            Node x = y.Left!;
            y.Left = x.Right;
            x.Right = y;
            UpdateHeight(y);
            UpdateHeight(x);
            return x;
        }

        private static Node RotateLeft(Node x)
        {
            Node y = x.Right!;
            x.Right = y.Left;
            y.Left = x;
            UpdateHeight(x);
            UpdateHeight(y);
            return y;
        }

        private static Node Rebalance(Node node)
        {
            UpdateHeight(node);
            int balance = HeightOf(node.Left) - HeightOf(node.Right);

            if (balance > 1)
            {
                if (HeightOf(node.Left!.Left) < HeightOf(node.Left.Right))
                    node.Left = RotateLeft(node.Left);          // left-right case
                return RotateRight(node);                       // left-left case
            }

            if (balance < -1)
            {
                if (HeightOf(node.Right!.Right) < HeightOf(node.Right.Left))
                    node.Right = RotateRight(node.Right);       // right-left case
                return RotateLeft(node);                        // right-right case
            }

            return node;
        }
    }
}
