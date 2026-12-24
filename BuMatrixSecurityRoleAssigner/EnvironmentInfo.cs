using System.Windows.Forms;
using McTools.Xrm.Connection;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>How the connected environment is named on screen.</summary>
    internal static class EnvironmentInfo
    {
        private const int MaxLength = 60;

        /// <summary>The connection's name, plus what the user marked it with in XrmToolBox, for example "Production".</summary>
        public static string NameOf(ConnectionDetail connection)
        {
            if (connection == null) return "not connected";
            var mark = connection.IsEnvironmentHighlightSet ? connection.EnvironmentHighlightingInfo?.Text : null;
            return string.IsNullOrWhiteSpace(mark) || connection.ConnectionName == mark
                ? connection.ConnectionName
                : $"{connection.ConnectionName} ({mark})";
        }

        /// <summary>A status strip leaves out an item that doesn't fit, so a long name is shortened.</summary>
        public static void Show(ToolStripStatusLabel label, ConnectionDetail connection)
        {
            var name = NameOf(connection);
            label.Text = "Environment: " + (name.Length > MaxLength ? name.Substring(0, MaxLength) + "\u2026" : name);
            label.AccessibleName = "Environment: " + name;
            label.ToolTipText = connection == null ? null : name + "\r\n" + connection.WebApplicationUrl;
        }
    }
}
