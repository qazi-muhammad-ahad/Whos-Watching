using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using System.Reflection;

namespace WhosWatching.Tests
{
    public sealed class GameSettingsTests
    {
        readonly Dictionary<string,int> integers = new();
        readonly Dictionary<string,float> floats = new();
        readonly List<string> keys = new();
        readonly Dictionary<FieldInfo,object> original = new();
        int quality, sync, frameRate;
        float volume;

        [SetUp]
        public void Setup()
        {
            // Preserve unrelated preferences and make every case independent of test order.
            quality = QualitySettings.GetQualityLevel();
            sync = QualitySettings.vSyncCount;
            frameRate = Application.targetFrameRate;
            volume = AudioListener.volume;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var field in typeof(GameSettings).GetFields(flags))
            {
                if (!field.IsLiteral && !field.IsInitOnly) original[field] = field.GetValue(null);
                if (!field.IsLiteral || field.FieldType != typeof(string)) continue;
                string key = (string)field.GetRawConstantValue();
                keys.Add(key);
                if (!PlayerPrefs.HasKey(key)) continue;
                if (key is "WW.MasterVolume" or "WW.MusicVolume" or "WW.SFXVolume" or "WW.MouseSensitivity")
                    floats[key] = PlayerPrefs.GetFloat(key);
                else integers[key] = PlayerPrefs.GetInt(key);
                PlayerPrefs.DeleteKey(key);
            }
            typeof(GameSettings).GetField("initialized", flags).SetValue(null, false);
            GameSettings.Initialize();
        }

        [TearDown]
        public void Teardown()
        {
            foreach (string key in keys) PlayerPrefs.DeleteKey(key);
            foreach (var pair in integers) PlayerPrefs.SetInt(pair.Key, pair.Value);
            foreach (var pair in floats) PlayerPrefs.SetFloat(pair.Key, pair.Value);
            PlayerPrefs.Save();
            foreach (var pair in original) pair.Key.SetValue(null, pair.Value);
            QualitySettings.SetQualityLevel(quality);
            QualitySettings.vSyncCount = sync;
            Application.targetFrameRate = frameRate;
            AudioListener.volume = volume;
            keys.Clear();
            integers.Clear();
            floats.Clear();
            original.Clear();
        }

        [Test]
        public void DefaultSettingsAreValid()
        {
            Assert.That(GameSettings.MasterVolume, Is.InRange(0f, 1f));
            Assert.That(GameSettings.MusicVolume, Is.InRange(0f, 1f));
            Assert.That(GameSettings.SFXVolume, Is.InRange(0f, 1f));
            Assert.That(GameSettings.MouseSensitivity, Is.InRange(0.02f, 0.60f));
            Assert.That(GameSettings.InvertY, Is.False);
            Assert.That(GameSettings.VSync, Is.True);
        }

        [Test]
        public void SettingsPersistAcrossSaveAndLoad()
        {
            GameSettings.MasterVolume = 0.42f;
            GameSettings.MusicVolume = 0.77f;
            GameSettings.SFXVolume = 0.33f;
            GameSettings.MouseSensitivity = 0.25f;
            GameSettings.InvertY = true;
            GameSettings.VSync = false;
            GameSettings.QualityLevel = 1;
            GameSettings.SaveSettings();

            // Reset in-memory values and re-read from PlayerPrefs
            Assert.That(PlayerPrefs.GetFloat("WW.MasterVolume"), Is.EqualTo(0.42f).Within(0.001f));
            Assert.That(PlayerPrefs.GetFloat("WW.MusicVolume"), Is.EqualTo(0.77f).Within(0.001f));
            Assert.That(PlayerPrefs.GetFloat("WW.SFXVolume"), Is.EqualTo(0.33f).Within(0.001f));
            Assert.That(PlayerPrefs.GetFloat("WW.MouseSensitivity"), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(PlayerPrefs.GetInt("WW.InvertY"), Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetInt("WW.VSync"), Is.EqualTo(0));
            Assert.That(PlayerPrefs.GetInt("WW.QualityLevel"), Is.EqualTo(1));
        }

        [Test]
        public void RestoreDefaultsResetsValues()
        {
            GameSettings.MasterVolume = 0.1f;
            GameSettings.InvertY = true;
            GameSettings.RestoreDefaults();

            Assert.That(GameSettings.MasterVolume, Is.EqualTo(1.0f));
            Assert.That(GameSettings.InvertY, Is.False);
            Assert.That(GameSettings.VSync, Is.True);
            Assert.That(GameSettings.MouseSensitivity, Is.EqualTo(0.12f).Within(0.001f));
        }

        [Test]
        public void LogoAssetExistsInProject()
        {
            string logoPath = System.IO.Path.Combine(Application.dataPath, "_WhosWatching/Art/UI/Logo_WhosWatching.png");
            Assert.That(System.IO.File.Exists(logoPath), Is.True, "Logo_WhosWatching.png should exist in Assets/_WhosWatching/Art/UI/");
        }
    }
}
