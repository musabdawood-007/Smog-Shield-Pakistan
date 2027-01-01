using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Sorting
{
    public static class SelectionSort
    {
        public static void Sort<T>(IList<T> list, Func<T, double> key, bool descending = false)
        {
            int n = list.Count;
            for (int i = 0; i < n - 1; i++)
            {
                int selected = i;
                for (int j = i + 1; j < n; j++)
                {
                    double a = key(list[j]);
                    double b = key(list[selected]);
                    if (descending ? a > b : a < b)
                        selected = j;
                }

                if (selected != i)
                {
                    T tmp = list[i];
                    list[i] = list[selected];
                    list[selected] = tmp;
                }
            }
        }
    }
}
