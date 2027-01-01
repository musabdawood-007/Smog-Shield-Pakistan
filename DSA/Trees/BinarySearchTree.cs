using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using SmogShield_Pakistan.DSA.Queue;
using SmogShield_Pakistan.DSA.Stack;

namespace SmogShield_Pakistan.DSA.Trees
{
    /// <summary>
    /// Plain (unbalanced) Binary Search Tree: smaller keys go left, bigger keys go right.
    /// Insert / Find are O(h) where h is the height - O(log n) for random data but O(n) when the data
    /// arrives already sorted (the tree turns into a linked list). <see cref="AvlTree{TKey,TValue}"/> fixes that.
    /// Equal keys are stored together in insertion order. All traversals are iterative (own ArrayStack).
    /// </summary>
    public sealed class BinarySearchTree<TKey, TValue>
    {
        private sealed class Node
        {
            public TKey Key;
            public List<TValue> Values = new();
            public Node? Left;
            public Node? Right;

            public Node(TKey key, TValue value)
            {
                Key = key;
                Values.Add(value);
            }
        }

        private readonly IComparer<TKey> _comparer;
        private Node? _root;

        /// <summary>Number of stored values.</summary>
        public int Count { get; private set; }

        /// <summary>Number of levels (0 for an empty tree).</summary>
        public int Height { get; private set; }

        public BinarySearchTree(IComparer<TKey>? comparer = null)
        {
            _comparer = comparer ?? Comparer<TKey>.Default;
        }

        public void Insert(TKey key, TValue value)
        {
            Count++;

            if (_root is null)
            {
                _root = new Node(key, value);
                Height = 1;
                return;
            }

            var current = _root;
            int depth = 1;

            while (true)
            {
                int cmp = _comparer.Compare(key, current.Key);
                if (cmp == 0)
                {
                    current.Values.Add(value);
                    return;
                }

                depth++;
                if (cmp < 0)
                {
                    if (current.Left is null)
                    {
                        current.Left = new Node(key, value);
                        break;
                    }
                    current = current.Left;
                }
                else
                {
                    if (current.Right is null)
                    {
                        current.Right = new Node(key, value);
                        break;
                    }
                    current = current.Right;
                }
            }

            if (depth > Height) Height = depth;
        }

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

        /// <summary>Same as <see cref="Find(TKey)"/> but also reports how many nodes were compared (at most the height).</summary>
        public IReadOnlyList<TValue> Find(TKey key, out int comparisons)
        {
            comparisons = 0;
            var node = _root;
            while (node is not null)
            {
                comparisons++;
                int cmp = _comparer.Compare(key, node.Key);
                if (cmp == 0) return node.Values;
                node = cmp < 0 ? node.Left : node.Right;
            }
            return Array.Empty<TValue>();
        }

        /// <summary>One node of <see cref="Snapshot"/>. Slot = position in its level if the tree were complete (left child = 2*slot, right = 2*slot+1).</summary>
        public readonly record struct NodeInfo(TKey Key, int Depth, int Slot, int Count);

        /// <summary>Level-order (BFS with our FifoQueue) list of the nodes down to <paramref name="maxDepth"/> (root = depth 0); used to draw the tree.</summary>
        public List<NodeInfo> Snapshot(int maxDepth)
        {
            var result = new List<NodeInfo>();
            if (_root is null || maxDepth < 0) return result;

            var queue = new FifoQueue<(Node Node, int Depth, int Slot)>();
            queue.Enqueue((_root, 0, 0));

            while (queue.Count > 0)
            {
                var (node, depth, slot) = queue.Dequeue();
                result.Add(new NodeInfo(node.Key, depth, slot, node.Values.Count));
                if (depth >= maxDepth) continue;

                if (node.Left is not null) queue.Enqueue((node.Left, depth + 1, slot * 2));
                if (node.Right is not null) queue.Enqueue((node.Right, depth + 1, slot * 2 + 1));
            }
            return result;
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

        /// <summary>Left, node, right - ascending key order.</summary>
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
                foreach (TValue v in current.Values)
                    yield return new KeyValuePair<TKey, TValue>(current.Key, v);
                current = current.Right;
            }
        }

        /// <summary>Node, left, right - the order you would copy the tree in.</summary>
        public IEnumerable<KeyValuePair<TKey, TValue>> PreOrder()
        {
            var stack = new ArrayStack<Node>();
            if (_root is not null) stack.Push(_root);

            while (!stack.IsEmpty)
            {
                var node = stack.Pop()!;
                foreach (TValue v in node.Values)
                    yield return new KeyValuePair<TKey, TValue>(node.Key, v);

                if (node.Right is not null) stack.Push(node.Right);   // pushed first -> visited last
                if (node.Left is not null) stack.Push(node.Left);
            }
        }

        /// <summary>Left, right, node - children before their parent (the order used to delete a tree).</summary>
        public IEnumerable<KeyValuePair<TKey, TValue>> PostOrder()
        {
            var pending = new ArrayStack<Node>();
            var output = new ArrayStack<Node>();
            if (_root is not null) pending.Push(_root);

            while (!pending.IsEmpty)
            {
                var node = pending.Pop()!;
                output.Push(node);
                if (node.Left is not null) pending.Push(node.Left);
                if (node.Right is not null) pending.Push(node.Right);
            }

            while (!output.IsEmpty)
            {
                var node = output.Pop()!;
                foreach (TValue v in node.Values)
                    yield return new KeyValuePair<TKey, TValue>(node.Key, v);
            }
        }

        public void Clear()
        {
            _root = null;
            Count = 0;
            Height = 0;
        }
    }
}
