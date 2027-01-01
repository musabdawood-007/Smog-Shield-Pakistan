using System;
using System.Collections.Generic;

namespace SmogShield_Pakistan.DSA.Sorting
{
    public static class InsertionSort
    {
        public static void Sort<T>(IList<T> list, Func<T, double> key, bool descending = false)
        {
            for (int i = 1; i < list.Count; i++)
            {
                T current = list[i];
                double currentKey = key(current);
                int j = i - 1;

                while (j >= 0)
                {
                    double prevKey = key(list[j]);
                    bool shift = descending ? prevKey < currentKey : prevKey > currentKey;
                    if (!shift) break;
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = current;
            }
        }
    }
}
