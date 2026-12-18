using System.Globalization;
using System.Text;

namespace ArrowEscape.Level
{
    /// <summary>
    /// Writes a level in the same hand-editable layout as the sample files (one arrow per line).
    /// JsonUtility.ToJson would put every number on its own line, which is hard to edit by hand.
    /// </summary>
    public static class LevelJsonWriter
    {
        public static string ToJson(LevelData data)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"width\": ").Append(data.width).Append(",\n");
            sb.Append("  \"height\": ").Append(data.height).Append(",\n");
            if (!string.IsNullOrWhiteSpace(data.arrowColor))
                sb.Append("  \"arrowColor\": \"").Append(data.arrowColor.Trim()).Append("\",\n");
            sb.Append("  \"arrows\": [\n");

            var arrows = data.arrows ?? new ArrowEntry[0];
            for (int i = 0; i < arrows.Length; i++)
            {
                var a = arrows[i];
                string dir = ("\"" + a.dir + "\",").PadRight(8);
                sb.Append("    { \"dir\": ").Append(dir).Append(" \"cells\": [");
                for (int k = 0; k < a.cells.Length; k += 2)
                {
                    if (k > 0) sb.Append(", ");
                    sb.Append(a.cells[k].ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(a.cells[k + 1].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("] }").Append(i < arrows.Length - 1 ? ",\n" : "\n");
            }

            sb.Append("  ]\n}\n");
            return sb.ToString();
        }
    }
}
