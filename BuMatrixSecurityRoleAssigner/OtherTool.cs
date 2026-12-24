using System;
using System.Linq;
using System.Runtime.CompilerServices;
using XrmToolBox;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>XrmToolBox finds the tool that gets a message by its exact name, and a renamed tool may not be updated yet.</summary>
    internal static class OtherTool
    {
        /// <summary>The first of these names that is installed, or null if none is or the host doesn't say.</summary>
        public static string InstalledName(params string[] names)
        {
            try
            {
                return Find(names);
            }
            catch (Exception)
            {
                // The host's list of tools is not part of what it promises to plugins.
                return null;
            }
        }

        // On its own, because a host without this list already fails when the method is prepared to run.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Find(string[] names) =>
            names.FirstOrDefault(name => PluginManagerExtended.Instance.PluginsExt.Any(tool => tool.Metadata.Name == name));
    }
}
