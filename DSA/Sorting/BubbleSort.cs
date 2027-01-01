using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Sorting
{
    public static class BubbleSort
    {
        public static void Sort<T>(IList<T> list, Func<T, double> key, bool descending = false)
        {
            int n = list.Count;
            for (int i = 0; i < n - 1; i++)
            {
                bool swapped = false;
                for (int j = 0; j < n - i - 1; j++)
                {
                    double a = key(list[j]);
                    double b = key(list[j + 1]);
                    if (descending ? a < b : a > b)
                    {
                        T tmp = list[j];
                        list[j] = list[j + 1];
                        list[j + 1] = tmp;
                        swapped = true;
                    }
                }
                if (!swapped) break;
            }
        }
    }
}
