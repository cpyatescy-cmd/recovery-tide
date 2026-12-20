using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RecoveryTide.EditorTools
{
    /// <summary>
    /// Batch-mode test entrypoints (.studio/TECH_SPEC.md section 6.2 / 7.2).
    ///   -executeMethod RecoveryTide.EditorTools.RecoveryTestRunner.RunAll
    /// Steps: (1) csc harnesses Tools/LocalPreview/run_core_tests.ps1 + run_sim_tests.ps1 when their test
    /// sources exist; (2) in-Unity bridge RecoveryTide.EditorTools.RecoveryGameplayTests.RunAll by reflection
    /// when the type exists; (3) RecoveryProjectBuilder.BuildWindows (exits 0/1 in batch mode).
    /// Markers: [RecoveryTide][TEST] lines, "RECOVERY TIDE TESTS PASSED" / "RECOVERY TIDE TESTS FAILED".
    /// </summary>
    public static class RecoveryTestRunner
    {
        public const string GameplayTestsTypeName = "RecoveryTide.EditorTools.RecoveryGameplayTests";
        public const string Marker = "[RecoveryTide][TEST]";

        [MenuItem("Recovery Tide/5. Run Core Tests (csc)")]
        public static void RunCoreTests()
        {
            bool ok = RunHarness("run_core_tests.ps1", "CoreTests.cs", "core");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Recovery Tide/6. Run Sim Tests (csc)")]
        public static void RunSimTests()
        {
            bool ok = RunHarness("run_sim_tests.ps1", "SimTests.cs", "sim");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Recovery Tide/4. Run All Tests + Build")]
        public static void RunAll()
        {
            bool ok = true;
            Debug.Log(Marker + " RUNALL start (project=" + Directory.GetCurrentDirectory() + ")");
            Debug.Log(Marker + " scaffold OK");

            ok &= RunHarness("run_core_tests.ps1", "CoreTests.cs", "core");
            ok &= RunHarness("run_sim_tests.ps1", "SimTests.cs", "sim");
            ok &= RunGameplayBridge();

            if (!ok)
            {
                Debug.Log(Marker + " FAIL - see PASS/FAIL lines above");
                Debug.Log("RECOVERY TIDE TESTS FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            Debug.Log(Marker + " PASS all suites");
            Debug.Log("RECOVERY TIDE TESTS PASSED");
            RecoveryProjectBuilder.BuildWindows();
        }

        static bool RunGameplayBridge()
        {
            try
            {
                Type t = RecoveryProjectBuilder.FindType(GameplayTestsTypeName);
                if (t == null)
                {
                    Debug.Log(Marker + " PENDING gameplay bridge (" + GameplayTestsTypeName + " not present yet)");
                    return true;
                }
                MethodInfo m = t.GetMethod("RunAll", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (m == null)
                {
                    Debug.Log(Marker + " FAIL gameplay bridge has no public static RunAll()");
                    return false;
                }
                object res = m.Invoke(null, null);
                bool pass = !(res is bool) || (bool)res;
                Debug.Log(Marker + (pass ? " PASS" : " FAIL") + " gameplay bridge");
                return pass;
            }
            catch (Exception ex)
            {
                Exception inner = (ex is TargetInvocationException && ex.InnerException != null) ? ex.InnerException : ex;
                Debug.Log(Marker + " FAIL gameplay bridge threw: " + inner.GetType().Name + ": " + inner.Message);
                return false;
            }
        }

        static bool RunHarness(string scriptName, string testSourceName, string label)
        {
            string toolsDir = Path.Combine(Directory.GetCurrentDirectory(), "Tools", "LocalPreview");
            string script = Path.Combine(toolsDir, scriptName);
            string testSource = Path.Combine(toolsDir, testSourceName);
            if (!File.Exists(script) || !File.Exists(testSource))
            {
                Debug.Log(Marker + " PENDING " + label + " harness (" + scriptName + " / " + testSourceName + " not present yet)");
                return true;
            }
            var sb = new StringBuilder();
            int exitCode = -999;
            try
            {
                var psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"";
                psi.WorkingDirectory = Directory.GetCurrentDirectory();
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (var proc = new Process())
                {
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(600000))
                    {
                        try { proc.Kill(); } catch (Exception) { }
                        Debug.Log(Marker + " FAIL " + label + " harness timed out after 600 s");
                        return false;
                    }
                    proc.WaitForExit();
                    exitCode = proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Debug.Log(Marker + " FAIL " + label + " harness could not run: " + ex.Message);
                return false;
            }
            string text;
            lock (sb) text = sb.ToString();
            string[] lines = text.Replace("\r", "").Split('\n');
            int shown = 0;
            for (int i = lines.Length - 1; i >= 0 && shown < 14; i--)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0) continue;
                Debug.Log(Marker + " " + label + "| " + ln);
                shown++;
            }
            if (exitCode != 0)
            {
                Debug.Log(Marker + " FAIL " + label + " harness exit code " + exitCode);
                return false;
            }
            Debug.Log(Marker + " PASS " + label + " harness (exit 0)");
            return true;
        }
    }
}
