using System;
using System.Collections.Generic;
using SmogShield_Pakistan.DSA.Hashing;
using SmogShield_Pakistan.DSA.Queue;
using SmogShield_Pakistan.DSA.Stack;

namespace SmogShield_Pakistan.DSA.Graphs
{
    /// <summary>
    /// Undirected, unweighted graph stored as an adjacency list (a hash table: vertex -> list of neighbours).
    /// BFS uses our FifoQueue, DFS uses our ArrayStack. V = vertices, E = edges:
    /// BFS / DFS / ShortestPath are O(V + E).
    /// </summary>
    public sealed class Graph<T> where T : notnull
    {
        private readonly IEqualityComparer<T> _comparer;
        private readonly HashTable<T, List<T>> _adjacency;

        public int VertexCount => _adjacency.Count;
        public int EdgeCount { get; private set; }

        private readonly List<(T A, T B)> _edges = new();

        /// <summary>Every edge once, in the order it was added (used to draw the map).</summary>
        public IReadOnlyList<(T A, T B)> Edges => _edges;

        public Graph(IEqualityComparer<T>? comparer = null)
        {
            _comparer = comparer ?? EqualityComparer<T>.Default;
            _adjacency = new HashTable<T, List<T>>(_comparer);
        }

        /// <summary>Every vertex (hash order).</summary>
        public IEnumerable<T> Vertices()
        {
            foreach (var item in _adjacency.Items())
                yield return item.Key;
        }

        public bool Contains(T vertex) => _adjacency.ContainsKey(vertex);

        public void AddVertex(T vertex)
        {
            if (!_adjacency.ContainsKey(vertex))
                _adjacency.Put(vertex, new List<T>());
        }

        public void AddEdge(T a, T b)
        {
            if (_comparer.Equals(a, b)) return;

            AddVertex(a);
            AddVertex(b);
            var listA = ListOf(a);
            var listB = ListOf(b);

            foreach (T n in listA)
                if (_comparer.Equals(n, b)) return;       // edge already exists

            listA.Add(b);
            listB.Add(a);
            _edges.Add((a, b));
            EdgeCount++;
        }

        public IReadOnlyList<T> Neighbors(T vertex) =>
            _adjacency.TryGetValue(vertex, out var list) ? list : Array.Empty<T>();

        /// <summary>Breadth-first order from <paramref name="start"/> with the number of hops to each vertex.</summary>
        public List<(T Vertex, int Hops)> BreadthFirst(T start)
        {
            var order = new List<(T Vertex, int Hops)>();
            if (!Contains(start)) return order;

            var hops = new HashTable<T, int>(_comparer);
            var queue = new FifoQueue<T>();
            hops.Put(start, 0);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                T vertex = queue.Dequeue()!;
                hops.TryGetValue(vertex, out int h);
                order.Add((vertex, h));

                foreach (T next in Neighbors(vertex))
                {
                    if (hops.ContainsKey(next)) continue;
                    hops.Put(next, h + 1);
                    queue.Enqueue(next);
                }
            }
            return order;
        }

        /// <summary>Depth-first order from <paramref name="start"/> (iterative, explicit stack).</summary>
        public List<T> DepthFirst(T start)
        {
            var order = new List<T>();
            if (!Contains(start)) return order;

            var visited = new HashTable<T, bool>(_comparer);
            var stack = new ArrayStack<T>();
            stack.Push(start);

            while (!stack.IsEmpty)
            {
                T vertex = stack.Pop()!;
                if (visited.ContainsKey(vertex)) continue;

                visited.Put(vertex, true);
                order.Add(vertex);

                var neighbours = Neighbors(vertex);
                for (int i = neighbours.Count - 1; i >= 0; i--)      // reverse so the first neighbour is visited first
                    if (!visited.ContainsKey(neighbours[i]))
                        stack.Push(neighbours[i]);
            }
            return order;
        }

        /// <summary>Fewest-hops path from one vertex to another (empty list when there is no path).</summary>
        public List<T> ShortestPath(T from, T to)
        {
            var path = new List<T>();
            if (!Contains(from) || !Contains(to)) return path;

            var parent = new HashTable<T, T>(_comparer);
            var seen = new HashTable<T, bool>(_comparer);
            var queue = new FifoQueue<T>();
            seen.Put(from, true);
            queue.Enqueue(from);

            while (queue.Count > 0 && !seen.ContainsKey(to))
            {
                T vertex = queue.Dequeue()!;
                foreach (T next in Neighbors(vertex))
                {
                    if (seen.ContainsKey(next)) continue;
                    seen.Put(next, true);
                    parent.Put(next, vertex);
                    queue.Enqueue(next);
                }
            }

            if (!seen.ContainsKey(to)) return path;

            T current = to;
            path.Add(current);
            while (!_comparer.Equals(current, from))
            {
                parent.TryGetValue(current, out current!);
                path.Add(current);
            }
            path.Reverse();
            return path;
        }

        /// <summary>The closest vertices (fewest hops, BFS order) that satisfy <paramref name="predicate"/>, start excluded.</summary>
        public List<(T Vertex, int Hops)> Nearest(T start, Func<T, bool> predicate, int max)
        {
            var found = new List<(T Vertex, int Hops)>();
            if (max <= 0) return found;

            foreach (var (vertex, hops) in BreadthFirst(start))
            {
                if (hops == 0 || !predicate(vertex)) continue;
                found.Add((vertex, hops));
                if (found.Count >= max) break;
            }
            return found;
        }

        private List<T> ListOf(T vertex)
        {
            _adjacency.TryGetValue(vertex, out var list);
            return list!;
        }
    }
}
