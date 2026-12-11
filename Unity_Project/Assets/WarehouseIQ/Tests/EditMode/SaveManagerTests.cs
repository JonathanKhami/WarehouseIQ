using System.IO;
using NUnit.Framework;
using UnityEngine;
using WarehouseIQ.Core;
using WarehouseIQ.Runtime;

namespace WarehouseIQ.Tests
{
    /// <summary>Unity-only tests: real JsonUtility serialization and file handling.</summary>
    [TestFixture]
    public class SaveManagerTests
    {
        private string directory;
        private string path;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "WarehouseIQTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "profile.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void MissingFileGivesDefaultProfile()
        {
            var profile = new SaveManager(path).Load();
            Assert.IsNotNull(profile);
            Assert.AreEqual(0, profile.HighScore);
            Assert.AreEqual(0, profile.ShiftsPlayed);
        }

        [Test]
        public void SaveThenLoadRoundTripsAllFields()
        {
            var manager = new SaveManager(path);
            var profile = PlayerProfile.CreateDefault();
            profile.SelectedDifficulty = (int)Difficulty.Hard;
            profile.SelectedStrategy = (int)SchedulingStrategy.FirstInFirstOut;
            var sim = new ShiftSimulation(ShiftConfig.ForDifficulty(Difficulty.Easy, 2), SchedulingStrategy.PriorityDistance);
            var result = sim.RunToEnd();
            profile.RecordShift(result);
            Assert.IsTrue(manager.Save(profile));

            var loaded = manager.Load();
            Assert.AreEqual((int)Difficulty.Hard, loaded.SelectedDifficulty);
            Assert.AreEqual((int)SchedulingStrategy.FirstInFirstOut, loaded.SelectedStrategy);
            Assert.AreEqual(result.FinalScore, loaded.HighScore);
            Assert.AreEqual(1, loaded.History.Count);
            Assert.AreEqual(result.OrdersCompleted, loaded.History[0].OrdersCompleted);
            Assert.AreEqual(result.Robots.Count, loaded.History[0].Robots.Count);
        }

        [Test]
        public void CorruptFileFallsBackToDefaultsAndKeepsBackup()
        {
            File.WriteAllText(path, "{ this is not json ]");
            var manager = new SaveManager(path);
            var profile = manager.Load();
            Assert.IsNotNull(profile);
            Assert.AreEqual(0, profile.HighScore);
            Assert.IsNotNull(manager.LastError);
            Assert.IsTrue(File.Exists(path + ".corrupt"));
        }

        [Test]
        public void InvalidValuesInFileAreRepaired()
        {
            File.WriteAllText(path, "{\"SaveVersion\":1,\"SelectedDifficulty\":77,\"HighScore\":-5,\"ShiftsPlayed\":1,\"ShiftsWon\":4}");
            var profile = new SaveManager(path).Load();
            Assert.AreEqual((int)Difficulty.Normal, profile.SelectedDifficulty);
            Assert.AreEqual(0, profile.HighScore);
            Assert.AreEqual(1, profile.ShiftsWon);
        }

        [Test]
        public void ReportExporterWritesCsvFile()
        {
            var config = ShiftConfig.ForDifficulty(Difficulty.Easy, 5);
            config.ShiftDuration = 90f;
            var sim = new ShiftSimulation(config, SchedulingStrategy.PriorityDistance);
            var result = sim.RunToEnd();
            string written = ReportExporter.Export(sim, result, directory);
            Assert.IsNotNull(written);
            Assert.IsTrue(File.Exists(written));
            StringAssert.Contains("orders_received", File.ReadAllText(written));
        }
    }
}
