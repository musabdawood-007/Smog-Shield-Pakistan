using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Sorting
{
    /// <summary>
    /// Quick Sort (divide and conquer). Average O(n log n), worst O(n^2).
    /// The pivot is chosen with median-of-three so already-sorted input no longer triggers the worst case,
    /// and the loop always recurses into the smaller half so the call stack stays O(log n).
    /// </summary>
    public static class QuickSort
    {
        public static void Sort<T>(IList<T> list, Func<T, double> key, bool descending = false)
        {
            if (list.Count <= 1) return;
            SortInternal(list, 0, list.Count - 1, key, descending);
        }

        private static void SortInternal<T>(IList<T> list, int low, int high,
            Func<T, double> key, bool descending)
        {
            while (low < high)
            {
                MedianOfThreeToEnd(list, low, high, key, descending);
                int pivot = Partition(list, low, high, key, descending);

                if (pivot - low < high - pivot)
                {
                    SortInternal(list, low, pivot - 1, key, descending);
                    low = pivot + 1;
                }
                else
                {
                    SortInternal(list, pivot + 1, high, key, descending);
                    high = pivot - 1;
                }
            }
        }

        private static void MedianOfThreeToEnd<T>(IList<T> list, int low, int high,
            Func<T, double> key, bool descending)
        {
            int mid = low + (high - low) / 2;

            if (Before(key(list[mid]), key(list[low]), descending)) Swap(list, low, mid);
            if (Before(key(list[high]), key(list[low]), descending)) Swap(list, low, high);
            if (Before(key(list[high]), key(list[mid]), descending)) Swap(list, mid, high);

            // list[mid] is now the median - move it to the end so Partition uses it as the pivot.
            Swap(list, mid, high);
        }

        private static bool Before(double a, double b, bool descending) => descending ? a > b : a < b;

        private static void Swap<T>(IList<T> list, int i, int j)
        {
            if (i == j) return;
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }

        private static int Partition<T>(IList<T> list, int low, int high,
            Func<T, double> key, bool descending)
        {
            double pivot = key(list[high]);
            int i = low - 1;

            for (int j = low; j < high; j++)
            {
                double current = key(list[j]);
                if (descending ? current >= pivot : current <= pivot)
                {
                    i++;
                    Swap(list, i, j);
                }
            }

            Swap(list, i + 1, high);
            return i + 1;
        }
    }
}
