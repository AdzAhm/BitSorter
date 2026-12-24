using System.Text.Json.Serialization;
using BitSorter.Board;

namespace BitSorter.Web
{
    /// <summary>
    /// Reads and writes the records the document layer saves and the exercises ship as. Unity reads them with
    /// <c>JsonUtility</c>; here the reader is generated at compile time, since a trimmed build has no reflection to rely on.
    /// </summary>
    [JsonSourceGenerationOptions(IncludeFields = true)]
    [JsonSerializable(typeof(ExerciseRecord))]
    [JsonSerializable(typeof(ProjectRecord))]
    internal sealed partial class Records : JsonSerializerContext
    {
    }
}
