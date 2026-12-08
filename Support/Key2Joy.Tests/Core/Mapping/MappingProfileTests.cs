using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Key2Joy.Config;
using Key2Joy.Mapping;
using Key2Joy.Mapping.Actions;
using Key2Joy.Mapping.Triggers;
using Key2Joy.Tests.Core.Config;
using Key2Joy.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Key2Joy.Tests.Core.Mapping;

[TestClass]
public class MappingProfileTests
{
    private const string TestExtension = ".k2j-test.json";
    private MockConfigManager configManager;

    [TestInitialize]
    public void Initialize()
    {
        this.configManager = MockConfigManager.LoadOrCreateMock();
        ServiceContainer.Register<IConfigManager>(this.configManager);

        ActionsRepository.Buffer();
        TriggersRepository.Buffer();
        ExposedEnumerationRepository.Buffer();
    }

    [TestCleanup]
    public void Cleanup() => MockConfigManager.RemoveConfigStub();

    [TestMethod]
    public void ResolveLastLoadedProfilePath_WhenLastLoadedProfileIsNull_ShouldReturnDefaultPath()
    {
        this.configManager.GetConfigState().LastLoadedProfile = null;

        var result = MappingProfile.ResolveLastLoadedProfilePath();

        Assert.AreEqual(MappingProfile.GetDefaultPath(), result);
    }

    [TestMethod]
    public void ResolveLastLoadedProfilePath_WhenLastLoadedProfileDoesNotExist_ShouldExtractDefaultAndReturnDefaultPath()
    {
        this.configManager.GetConfigState().LastLoadedProfile = "NonExistentPath";

        var result = MappingProfile.ResolveLastLoadedProfilePath();

        Assert.AreEqual(MappingProfile.GetDefaultPath(), result);
        Assert.IsTrue(File.Exists(MappingProfile.GetDefaultPath())); // Ensure default path is extracted
    }

    [TestMethod]
    public void ResolveLastLoadedProfilePath_WhenLastLoadedProfileExists_ShouldReturnLastLoadedPath()
    {
        var fakePath = "FakePath";
        this.configManager.GetConfigState().LastLoadedProfile = fakePath;
        File.Create(fakePath).Dispose(); // Create a fake file

        var result = MappingProfile.ResolveLastLoadedProfilePath();

        Assert.AreEqual(fakePath, result);

        File.Delete(fakePath);
    }

    [TestMethod]
    public void ResolveProfilePath_FileExists_ReturnsFilePath()
    {
        var fakePath = $"existingFile.{TestExtension}";
        File.Create(fakePath).Dispose(); // Create a fake file

        var resolvedPath = MappingProfile.ResolveProfilePath(fakePath);

        Assert.AreEqual(fakePath, resolvedPath);

        File.Delete(fakePath);
    }

    /// <summary>
    /// Writes the default profile with a hand-edited, invalid number (like in issue #147) and
    /// returns the 1-based line the invalid number is on.
    /// </summary>
    private static int WriteProfileWithInvalidNumber(string path)
    {
        var contents = Encoding.UTF8.GetString(MappingProfile.GetDefaultProfileContents());
        var lines = contents.Replace("\r\n", "\n").Split('\n');
        var lineIndex = Array.FindIndex(lines, l => l.Contains("\"InputScaleX\": 1,"));
        Assert.IsTrue(lineIndex >= 0, "The default profile no longer contains \"InputScaleX\": 1, so this test needs updating.");
        lines[lineIndex] = lines[lineIndex].Replace("\"InputScaleX\": 1,", "\"InputScaleX\": .1,");

        File.WriteAllText(path, string.Join("\n", lines));

        return lineIndex + 1;
    }

    [TestMethod]
    public void Load_WhenProfileContainsInvalidJson_ThrowsLoadExceptionWithLocation()
    {
        var path = $"invalid-profile{TestExtension}";
        var expectedLine = WriteProfileWithInvalidNumber(path);

        try
        {
            var ex = Assert.ThrowsException<MappingProfileLoadException>(() => MappingProfile.Load(path));

            Assert.AreEqual(path, ex.FilePath);
            Assert.AreEqual(expectedLine, ex.LineNumber);
            StringAssert.Contains(ex.Message, $"line {expectedLine}");
            Assert.IsInstanceOfType(ex.InnerException, typeof(JsonException));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Writes the default profile after changing the first mapping's action, to make the JSON valid
    /// but structured in a way the loader doesn't expect.
    /// </summary>
    private static void WriteProfileWithEditedAction(string path, Action<JsonObject> editMappedOption)
    {
        var profile = JsonNode.Parse(MappingProfile.GetDefaultProfileContents())!;
        editMappedOption(profile["mappedOptions"]![0]!.AsObject());

        File.WriteAllText(path, profile.ToJsonString());
    }

    [TestMethod]
    public void Load_WhenActionTypeIsMissing_ThrowsLoadException()
    {
        var path = $"missing-type-profile{TestExtension}";
        WriteProfileWithEditedAction(path, option => option["action"]!.AsObject().Remove("$type"));

        try
        {
            var ex = Assert.ThrowsException<MappingProfileLoadException>(() => MappingProfile.Load(path));

            Assert.AreEqual(path, ex.FilePath);
            Assert.IsNotNull(ex.InnerException);
            StringAssert.Contains(ex.Message, "unexpected place");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Load_WhenActionIsNull_ThrowsLoadException()
    {
        var path = $"null-action-profile{TestExtension}";
        WriteProfileWithEditedAction(path, option => option["action"] = null);

        try
        {
            var ex = Assert.ThrowsException<MappingProfileLoadException>(() => MappingProfile.Load(path));

            Assert.AreEqual(path, ex.FilePath);
            Assert.IsNotNull(ex.InnerException);
            StringAssert.Contains(ex.Message, "unexpected place");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Load_WhenFileDoesNotExist_ThrowsLoadException()
    {
        var path = $"missing-profile{TestExtension}";

        var ex = Assert.ThrowsException<MappingProfileLoadException>(() => MappingProfile.Load(path));

        Assert.AreEqual(path, ex.FilePath);
    }

    [TestMethod]
    public void RestoreLastLoaded_WhenLastLoadedProfileIsInvalid_LoadsDefaultAndReportsError()
    {
        var path = Path.GetFullPath($"invalid-last-loaded{TestExtension}");
        WriteProfileWithInvalidNumber(path);
        var brokenContents = File.ReadAllText(path);
        this.configManager.GetConfigState().LastLoadedProfile = path;
        MappingProfile.ExtractDefaultIfNotExists();

        try
        {
            var profile = MappingProfile.RestoreLastLoaded(out var loadError, suppressMessageBox: true);

            Assert.IsNotNull(profile);
            Assert.IsTrue(profile.IsDefault);
            Assert.IsNotNull(loadError);
            Assert.AreEqual(path, loadError.FilePath);
            // The broken file must be left alone so the user can fix it
            Assert.AreEqual(brokenContents, File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void RestoreLastLoaded_WhenLastLoadedProfileIsValid_ReportsNoError()
    {
        var path = Path.GetFullPath($"valid-last-loaded{TestExtension}");
        MockConfigManager.CopyStubCurrentDefaultProfile(path);
        this.configManager.GetConfigState().LastLoadedProfile = path;

        try
        {
            var profile = MappingProfile.RestoreLastLoaded(out var loadError, suppressMessageBox: true);

            Assert.IsNull(loadError);
            Assert.IsNotNull(profile);
            Assert.AreEqual(path, profile.FilePath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ResolveProfilePath_FileDoesNotExist_ReturnsNull()
    {
        var fakePath = $"existingFile.{TestExtension}";
        var resolvedPath = MappingProfile.ResolveProfilePath(fakePath);

        Assert.IsNull(resolvedPath);
    }
}
