using System;
using System.Collections.Generic;
using SmogShield_Pakistan.DSA.Graphs;

namespace SmogShield_Pakistan.Services
{
    /// <summary>
    /// Graph of Pakistani cities: an edge joins two cities that are direct neighbours on a major highway
    /// (approximate adjacency, not exact distances). Used to suggest nearby cities that do have stations.
    /// </summary>
    public static class CityGraph
    {
        private static readonly Graph<string> Map = Build();

        private static Graph<string> Build()
        {
            var g = new Graph<string>(StringComparer.OrdinalIgnoreCase);

            string[,] roads =
            {
                { "Lahore", "Gujranwala" },   { "Lahore", "Faisalabad" },  { "Lahore", "Multan" },
                { "Lahore", "Islamabad" },    { "Gujranwala", "Islamabad" }, { "Gujranwala", "Sialkot" },
                { "Islamabad", "Rawalpindi" }, { "Islamabad", "Peshawar" }, { "Rawalpindi", "Peshawar" },
                { "Faisalabad", "Multan" },   { "Faisalabad", "Sargodha" }, { "Multan", "Bahawalpur" },
                { "Multan", "Quetta" },       { "Bahawalpur", "Sukkur" },   { "Sukkur", "Hyderabad" },
                { "Hyderabad", "Karachi" },   { "Karachi", "Quetta" },
                { "Lahore", "Narowal" },      { "Sialkot", "Narowal" },     { "Sialkot", "Zafarwal" },
                { "Narowal", "Zafarwal" },

                // Punjab: central and south-central corridor
                { "Lahore", "Sheikhupura" },  { "Sheikhupura", "Faisalabad" }, { "Lahore", "Kasur" },
                { "Kasur", "Okara" },         { "Okara", "Sahiwal" },       { "Okara", "Faisalabad" },
                { "Sahiwal", "Pakpattan" },   { "Sahiwal", "Khanewal" },    { "Khanewal", "Multan" },
                { "Khanewal", "Jhang Sadr" }, { "Jhang Sadr", "Faisalabad" }, { "Jhang Sadr", "Bhakkar" },
                { "Jhang Sadr", "Mianwali" }, { "Mianwali", "Bhakkar" },    { "Mianwali", "Sargodha" },

                // Punjab: Indus highway (N-55) and south Punjab
                { "Multan", "Muzaffargarh" }, { "Muzaffargarh", "Dera Ghazi Khan" },
                { "Dera Ghazi Khan", "Rahim Yar Khan" }, { "Muzaffargarh", "Rahim Yar Khan" },
                { "Rahim Yar Khan", "Bahawalpur" }, { "Rahim Yar Khan", "Sukkur" },

                // Punjab: G.T. road north-east
                { "Chakwal", "Rawalpindi" },  { "Chakwal", "Jhelum" },      { "Jhelum", "Rawalpindi" },
                { "Jhelum", "Gujrat" },       { "Gujrat", "Gujranwala" },   { "Gujrat", "Sialkot" },
                { "Hafizabad", "Gujranwala" },{ "Hafizabad", "Faisalabad" },

                // Azad Kashmir / KPK / Gilgit-Baltistan (Karakoram Highway corridor)
                { "Murree", "Islamabad" },    { "Murree", "Muzaffarabad" }, { "Muzaffarabad", "Abbottabad" },
                { "Abbottabad", "Islamabad" },{ "Abbottabad", "Gilgit" },   { "Skardu", "Gilgit" },

                // Sindh / Balochistan
                { "Larkana", "Sukkur" },      { "Nawabshah", "Hyderabad" },
                { "Khuzdar", "Quetta" },      { "Khuzdar", "Karachi" },     { "Gwadar", "Karachi" },

                // Cities that report live Hawanama data (kept in sync with the Compare dropdown)
                { "Arifwala", "Pakpattan" },  { "Arifwala", "Okara" },
                { "Baffa", "Abbottabad" },    { "Baffa", "Peshawar" },
                { "Khairpur Mir's", "Sukkur" },
                { "Kharian", "Gujrat" },      { "Kharian", "Jhelum" },
                { "Kot Addu", "Muzaffargarh" }, { "Kot Addu", "Dera Ghazi Khan" },
                { "Kotli Loharan", "Sialkot" }, { "Kotli Loharan", "Gujrat" },
                { "Ladhewala Waraich", "Gujranwala" }, { "Ladhewala Waraich", "Sheikhupura" },
                { "Lodhran", "Bahawalpur" },  { "Lodhran", "Multan" },
                { "Malir Cantonment", "Karachi" },
                { "Raiwind", "Lahore" },      { "Raiwind", "Kasur" },
                { "Rojhan", "Dera Ghazi Khan" }, { "Rojhan", "Rahim Yar Khan" },
            };

            for (int i = 0; i < roads.GetLength(0); i++)
                g.AddEdge(roads[i, 0], roads[i, 1]);

            return g;
        }

        public static bool Knows(string city) => !string.IsNullOrWhiteSpace(city) && Map.Contains(city);

        /// <summary>Names of up to <paramref name="max"/> nearest cities (BFS, fewest hops first) for which <paramref name="hasData"/> is true.</summary>
        public static List<string> NearbyWithData(string city, Func<string, bool> hasData, int max = 3)
        {
            var names = new List<string>();
            if (!Knows(city)) return names;

            foreach (var (vertex, _) in Map.Nearest(city, hasData, max))
                names.Add(vertex);
            return names;
        }

        /// <summary>All cities on the map, alphabetical.</summary>
        public static List<string> AllCities()
        {
            var cities = new List<string>(Map.Vertices());
            cities.Sort(StringComparer.OrdinalIgnoreCase);
            return cities;
        }

        public static List<(string City, int Hops)> BreadthFirst(string city)
        {
            var result = new List<(string City, int Hops)>();
            foreach (var (vertex, hops) in Map.BreadthFirst(city))
                result.Add((vertex, hops));
            return result;
        }

        public static List<string> DepthFirst(string city) => Map.DepthFirst(city);

        /// <summary>Every highway link once (for drawing the map).</summary>
        public static IReadOnlyList<(string A, string B)> Edges() => Map.Edges;

        public static int VertexCount => Map.VertexCount;
        public static int EdgeCount => Map.EdgeCount;

        public static IReadOnlyList<string> Route(string from, string to) => Map.ShortestPath(from, to);
    }
}
