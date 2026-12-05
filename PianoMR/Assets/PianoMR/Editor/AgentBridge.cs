using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Lets Claude run things in the open editor (instead of a headless Unity, which can't open the project while the
    /// editor has it). tools/unity_bridge.py drops a request into Temp/AgentBridge/ (request-&lt;id&gt;.json: refresh the
    /// assets first, then run a menu item or a static method); the editor picks it up, refreshes (recompiling changed
    /// scripts), runs it and writes result-&lt;id&gt;.json with what was logged meanwhile. Requests run one at a time, in
    /// order, not in Play mode. Temp/ is the editor's own scratch folder: nothing here is saved with the project.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentBridge
    {
        [Serializable] class Request { public string id, menu, method; public bool refresh; public double refreshedAt = -1; }
        [Serializable] class Result { public string id, error; public bool ok; public float seconds; public string[] log; }

        static readonly string Dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "AgentBridge");
        static string Active => Path.Combine(Dir, "active.json");
        static string CompileErrors => Path.Combine(Dir, "compile-errors.txt");
        static double _nextPoll;

        static AgentBridge()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "ready.txt"), DateTime.Now.ToString("s"));
            EditorApplication.update += Poll;
            CompilationPipeline.compilationStarted += _ => { try { File.Delete(CompileErrors); } catch { } };
            CompilationPipeline.assemblyCompilationFinished += (asm, messages) =>
            {
                var errors = messages.Where(m => m.type == CompilerMessageType.Error).Select(m => m.message).ToArray();
                if (errors.Length > 0) File.AppendAllLines(CompileErrors, errors);
            };
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 0.25;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            try { Step(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void Step()
        {
            Request req = null;
            if (File.Exists(Active)) req = JsonUtility.FromJson<Request>(File.ReadAllText(Active));
            else
            {
                var next = Directory.Exists(Dir) ? Directory.GetFiles(Dir, "request-*.json").OrderBy(f => f).FirstOrDefault() : null;
                if (next == null) return;
                try { req = JsonUtility.FromJson<Request>(File.ReadAllText(next)); }
                catch (IOException) { return; }                                     // still being written
                File.Delete(next);
                if (req == null || string.IsNullOrEmpty(req.id)) return;
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    Write(new Result { id = req.id, error = "The editor is in Play mode: stop it first.", log = new string[0] });
                    return;
                }
                if (req.refresh)
                {
                    // the refresh may recompile and reload the scripts: the request waits in active.json meanwhile
                    req.refreshedAt = EditorApplication.timeSinceStartup;
                    File.WriteAllText(Active, JsonUtility.ToJson(req));
                    AssetDatabase.Refresh();
                    return;
                }
            }
            // after a refresh, give a compile it set off a moment to start
            if (req.refresh && EditorApplication.timeSinceStartup - req.refreshedAt < 1.0) return;
            File.Delete(Active);
            Run(req);
        }

        static void Run(Request req)
        {
            var log = new List<string>();
            void Catch(string message, string stack, LogType type)
            {
                log.Add(type == LogType.Log ? message : $"{type}: {message}" + (type == LogType.Exception ? "\n" + stack : ""));
            }
            var result = new Result { id = req.id };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Application.logMessageReceived += Catch;
            try
            {
                if (EditorUtility.scriptCompilationFailed)
                {
                    string errors = File.Exists(CompileErrors) ? File.ReadAllText(CompileErrors) : "(see the Console)";
                    result.error = "Scripts don't compile:\n" + errors;
                }
                else if (!string.IsNullOrEmpty(req.menu))
                {
                    result.ok = EditorApplication.ExecuteMenuItem(req.menu);
                    if (!result.ok) result.error = $"No menu item \"{req.menu}\" (or it's disabled).";
                }
                else if (!string.IsNullOrEmpty(req.method))
                {
                    var method = FindMethod(req.method);
                    if (method == null) result.error = $"No static method {req.method} without parameters.";
                    else { method.Invoke(null, null); result.ok = true; }
                }
                else
                {
                    result.ok = true;                                               // a ping
                    log.Add($"Unity {Application.unityVersion}, scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().path}, " +
                            $"focused {UnityEditorInternal.InternalEditorUtility.isApplicationActive}");
                }
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                result.ok = false;
                result.error = inner.GetType().Name + ": " + inner.Message + "\n" + inner.StackTrace;
            }
            finally
            {
                Application.logMessageReceived -= Catch;
            }
            if (result.ok && log.Any(l => l.StartsWith("Error:") || l.StartsWith("Exception:")))
                result.error = "It ran, but logged errors (see log).";
            result.seconds = (float)watch.Elapsed.TotalSeconds;
            result.log = log.ToArray();
            Write(result);
        }

        static MethodInfo FindMethod(string fullName)
        {
            int dot = fullName.LastIndexOf('.');
            if (dot < 0) return null;
            string typeName = fullName.Substring(0, dot), name = fullName.Substring(dot + 1);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = asm.GetType(typeName);
                var m = type?.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (m != null) return m;
            }
            return null;
        }

        static void Write(Result result)
        {
            string path = Path.Combine(Dir, $"result-{result.id}.json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(result, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
        }
    }
}
