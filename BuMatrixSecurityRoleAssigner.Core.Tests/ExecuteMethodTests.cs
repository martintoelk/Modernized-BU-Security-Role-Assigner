using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class ExecuteMethodTests
    {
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
