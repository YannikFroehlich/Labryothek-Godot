using System.Text.Json;

namespace Labryothek.Core
{
    public static class MapLoader
    {
        public static string oldFile = string.Empty;

        public static List<Cell> LoadFromJson(string path)
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<List<Cell>>(json)
                ?? throw new InvalidDataException("Map file is empty.");
        }

        /// <summary>
        /// Get a random map path from the specified folder, avoiding the previously played map
        /// </summary>
        /// <param name="folder">z.b. "Assets/Maps/Easy"</param>
        /// <returns>Gibt den Exakten pfad der map zurück, oder string.Empty wenn der Ordner keine Maps enthält</returns>
        public static string GetRandomMapPath(string folder)
        {
            var files = Directory.GetFiles(folder, "*.json");
            if (files.Length == 0)
                return string.Empty;

            var candidates = files.Where(f => f != oldFile).ToArray();
            if (candidates.Length == 0)
                candidates = files; // only one map in this difficulty: repeat it

            oldFile = candidates[Random.Shared.Next(candidates.Length)];
            return oldFile;
        }
    }
}
