using System.Text.Json;
using Dictation.Core.Updating;
using Dictation.Tests.Infrastructure;

namespace Dictation.Tests.Core
{
    /// <summary>校验发行清单选择的主程序及磁盘上的对应文件。</summary>
    public sealed class UpdatePackageEntryPointTests
    {
        [Theory]
        [InlineData("Dictation.exe")]
        [InlineData("Dictation.Presentation.exe")]
        public void ReadInstalled_SupportedEntryPointAcceptsRelease(string executable)
        {
            using var directory = new TemporaryDirectory();
            WriteManifest(directory.Path, executable);
            File.WriteAllText(Path.Combine(directory.Path, executable), "main");

            var manifest = UpdatePackageValidator.ReadInstalled(directory.Path);

            Assert.Contains(executable, manifest.Files);
        }

        [Theory]
        [InlineData("Dictation.exe")]
        [InlineData("Dictation.Presentation.exe", "Dictation.exe")]
        [InlineData("tools/Dictation.exe")]
        public void ReadInstalled_MissingOrAmbiguousEntryPointRejectsRelease(params string[] executables)
        {
            using var directory = new TemporaryDirectory();
            WriteManifest(directory.Path, executables);
            File.WriteAllText(Path.Combine(directory.Path, "Dictation.Presentation.exe"), "main");

            Assert.Throws<InvalidDataException>(() => UpdatePackageValidator.ReadInstalled(directory.Path));
        }

        private static void WriteManifest(string root, params string[] executables)
        {
            var files = executables.Append("Updater/Dictation.Updater.exe").ToArray();
            File.WriteAllText(Path.Combine(root, "package-manifest.json"), JsonSerializer.Serialize(new { version = "2.0.3", files }));
        }
    }
}
