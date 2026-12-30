using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace WhosWatching.Tests
{
    // Use the licensed open Editor without locking or reopening the project in batch mode.
    public sealed class ProjectTestRun : ICallbacks
    {
        [MenuItem("Who's Watching/Run project EditMode tests")]
        static void Run()
        {
            var runner = ScriptableObject.CreateInstance<TestRunnerApi>();
            var callbacks = new ProjectTestRun();
            runner.RegisterCallbacks(callbacks);
            try
            {
                var filter = new Filter { testMode = TestMode.EditMode, assemblyNames = new[] { "WhosWatching.EditModeTests" } };
                runner.Execute(new ExecutionSettings(filter) { runSynchronously = true });
            }
            finally
            {
                runner.UnregisterCallbacks(callbacks);
                Object.DestroyImmediate(runner);
            }
        }

        public void RunFinished(ITestResultAdaptor result)
        {
            Directory.CreateDirectory("Logs");
            TestRunnerApi.SaveResultToFile(result, Path.GetFullPath("Logs/EditMode.xml"));
            Debug.Log($"WW_EDITMODE passed={result.PassCount} failed={result.FailCount} skipped={result.SkipCount}");
        }
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
    }
}
