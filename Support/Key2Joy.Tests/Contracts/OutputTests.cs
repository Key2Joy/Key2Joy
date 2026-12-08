using System;
using System.IO;
using Key2Joy.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Key2Joy.Tests.Contracts;

[TestClass]
public class OutputTests
{
    private string testDirectory;

    [TestInitialize]
    public void Setup()
    {
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"Key2JoyOutputTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(this.testDirectory))
        {
            Directory.Delete(this.testDirectory, true);
        }
    }

    [TestMethod]
    public void CanWriteToDirectory_WhenWritable_ReturnsTrueAndLeavesNoProbeFile()
    {
        var canWrite = Output.CanWriteToDirectory(this.testDirectory, out var error);

        Assert.IsTrue(canWrite, error?.Message);
        Assert.IsNull(error);
        Assert.AreEqual(0, Directory.GetFileSystemEntries(this.testDirectory).Length);
    }

    [TestMethod]
    public void CanWriteToDirectory_WhenDirectoryIsMissing_CreatesIt()
    {
        var directory = Path.Combine(this.testDirectory, "Missing", "Key2Joy");

        var canWrite = Output.CanWriteToDirectory(directory, out var error);

        Assert.IsTrue(canWrite, error?.Message);
        Assert.IsNull(error);
        Assert.IsTrue(Directory.Exists(directory));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(directory).Length);
    }

    [TestMethod]
    public void CanWriteToDirectory_WhenDirectoryCannotBeCreated_ReturnsFalseWithError()
    {
        // A file where the directory should be makes creating it fail, without having to change permissions.
        var directory = Path.Combine(this.testDirectory, "Key2Joy");
        File.WriteAllText(directory, string.Empty);

        var canWrite = Output.CanWriteToDirectory(directory, out var error);

        Assert.IsFalse(canWrite);
        Assert.IsInstanceOfType(error, typeof(IOException));
    }

    [TestMethod]
    public void CanWriteToAppDataDirectory_ChecksTheAppDataDirectory()
    {
        var canWrite = Output.CanWriteToAppDataDirectory(out var directory, out var error);

        // Whether it's writable depends on the machine (e.g. Controlled folder access), so only
        // check that the result is consistent and that the right directory was checked.
        Assert.AreEqual(canWrite, error == null);
        Assert.IsTrue(Path.IsPathFullyQualified(directory));
        Assert.AreEqual("Key2Joy", Path.GetFileName(directory));
    }

    [TestMethod]
    public void GetAppDataDirectoryNotWritableMessage_MentionsDirectoryAndError()
    {
        var message = Output.GetAppDataDirectoryNotWritableMessage(
            @"C:\Users\Someone\Documents\Key2Joy",
            new UnauthorizedAccessException("Access to the path is denied."));

        StringAssert.Contains(message, @"C:\Users\Someone\Documents\Key2Joy");
        StringAssert.Contains(message, "Access to the path is denied.");
    }
}
