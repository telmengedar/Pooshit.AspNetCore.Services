using System.Collections.Generic;
using System.Linq;

namespace Pooshit.AspNetCore.Services.Loggers;

/// <summary>
/// json line of a log entry, without null valued dictionary entries
/// </summary>
static class LogLine {

    /// <summary>
    /// formats a log entry
    /// </summary>
    /// <param name="entry">members of the log entry</param>
    /// <returns>json text of the entry</returns>
    public static string Format(Dictionary<string, object> entry) {
        return Json.Json.WriteString(WithoutNulls(entry));
    }

    static Dictionary<string, object> WithoutNulls(Dictionary<string, object> source) {
        return source.Where(member => member.Value != null)
                     .ToDictionary(member => member.Key,
                                   member => member.Value is Dictionary<string, object> nested ? WithoutNulls(nested) : member.Value);
    }
}
