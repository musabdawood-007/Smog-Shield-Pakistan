using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Searching
{
    /// <summary>
    /// Iterative Binary Search - O(log n) time, O(1) extra space.
    /// The list MUST already be sorted with the same comparer that is passed in.
    /// </summary>
    public static class BinarySearch
    {
        /// <summary>Returns the index of <paramref name="key"/> or -1 when it is not present.</summary>
        public static int IndexOf<T>(IReadOnlyList<T> sorted, T key, IComparer<T> comparer)
        {
            int low = 0;
            int high = sorted.Count - 1;

            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                int cmp = comparer.Compare(sorted[mid], key);

                if (cmp == 0) return mid;
                if (cmp < 0) low = mid + 1;
                else high = mid - 1;
            }
            return -1;
        }

        /// <summary>Case-insensitive search in a list sorted with StringComparer.OrdinalIgnoreCase.</summary>
        public static int IndexOf(IReadOnlyList<string> sorted, string key) =>
            IndexOf(sorted, key, StringComparer.OrdinalIgnoreCase);

        public static bool Contains(IReadOnlyList<string> sorted, string key) =>
            IndexOf(sorted, key) >= 0;
    }
}
