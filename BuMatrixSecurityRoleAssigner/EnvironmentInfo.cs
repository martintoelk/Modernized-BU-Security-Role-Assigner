using System;
using System.Windows.Forms;
using AddonLook;
using McTools.Xrm.Connection;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>How the connected environment is named on screen.</summary>
    internal static class EnvironmentInfo
    {
        private const int MaxLength = 60;

        /// <summary>
        /// The connection's name, the user who is impersonated, because that decides what is seen and changed,
        /// and what the user marked the connection with in XrmToolBox, for example "Production".
        /// </summary>
        /// <param name="withMark">False where the word Production stands beside it anyway.</param>
        public static string NameOf(ConnectionDetail connection, bool withMark = true)
        {
            if (connection == null) return "not connected";
            var mark = connection.IsEnvironmentHighlightSet ? connection.EnvironmentHighlightingInfo?.Text : null;
            var name = string.IsNullOrEmpty(connection.ImpersonatedUserName)
                ? connection.ConnectionName
                : $"{connection.ConnectionName} as {connection.ImpersonatedUserName}";
            return !withMark || string.IsNullOrWhiteSpace(mark) || (connection.ConnectionName ?? "").IndexOf(mark, StringComparison.OrdinalIgnoreCase) >= 0 ? name : $"{name} ({mark})";
        }

        /// <summary>XrmToolBox knows no type of an environment, only the text the user marked the connection with.</summary>
        public static bool IsProduction(ConnectionDetail connection) =>
            connection?.IsEnvironmentHighlightSet == true && Look.IsProduction(connection.EnvironmentHighlightingInfo?.Text);

        /// <summary>A tool strip leaves out an item that doesn't fit, so a long name is shortened.</summary>
        public static void Show(ToolStripLabel label, ConnectionDetail connection)
        {
            var name = NameOf(connection);
            label.Text = "Environment: " + (name.Length > MaxLength ? name.Substring(0, MaxLength) + "\u2026" : name);
            label.AccessibleName = "Environment: " + name;
            label.ToolTipText = connection == null ? null : name + "\r\n" + connection.WebApplicationUrl;
        }
    }
}
