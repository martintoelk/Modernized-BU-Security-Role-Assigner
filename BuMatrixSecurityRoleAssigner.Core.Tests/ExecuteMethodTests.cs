using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class ExecuteMethodTests
    {
        /// <summary>
        /// Without a connection, XrmToolBox asks for one and then finds the method again by its name.
        /// So a lambda throws, and so does a name with overloads. Neither shows while connected.
        /// The control needs WinForms, so this reads its source instead of loading it.
        /// </summary>
        [Fact]
        public void ExecuteMethod_IsOnlyGivenMethodsWithAUniqueName()
        {
            var source = File.ReadAllText(ControlPath());
            var calls = Regex.Matches(source, @"\bExecuteMethod\((.*)\);").Cast<Match>().Select(m => m.Groups[1].Value).ToList();

            Assert.NotEmpty(calls);
            Assert.All(calls, argument =>
            {
                Assert.Matches(@"^\w+$", argument);
                Assert.Single(Regex.Matches(source, @"\b(private|public|protected|internal)\b[^=;(]*\b" + argument + @"\(").Cast<Match>());
            });
        }

        private static string ControlPath([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here), "..", "BuMatrixSecurityRoleAssigner", "BuMatrixSecurityRoleAssignerControl.cs");
    }
}
