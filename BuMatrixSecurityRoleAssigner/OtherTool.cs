using System;
using System.Linq;
using System.Runtime.CompilerServices;
using XrmToolBox;

namespace BuMatrixSecurityRoleAssigner
{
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
                return null;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Find(string[] names) =>
            names.FirstOrDefault(name => PluginManagerExtended.Instance.PluginsExt.Any(tool => tool.Metadata.Name == name));
    }
}
