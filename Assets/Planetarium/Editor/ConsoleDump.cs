#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor helper: writes every message currently in the Console (errors, warnings, logs)
/// to Logs/ConsoleDump.txt so they can be read outside Unity.
/// Runs automatically a few seconds after each script reload, or via Tools > Dump Console To File.
/// </summary>
[InitializeOnLoad]
public static class ConsoleDump
{
    static double runAt;

    static ConsoleDump()
    {
        runAt = EditorApplication.timeSinceStartup + 5;
        EditorApplication.update += WaitAndDump;
    }

    static void WaitAndDump()
    {
        if (EditorApplication.timeSinceStartup < runAt) return;
        EditorApplication.update -= WaitAndDump;
        Dump();
    }

    [MenuItem("Tools/Dump Console To File")]
    public static void Dump()
    {
        try
        {
            Assembly editor = typeof(Editor).Assembly;
            Type logEntries = editor.GetType("UnityEditor.LogEntries");
            Type logEntry = editor.GetType("UnityEditor.LogEntry");
            MethodInfo start = logEntries.GetMethod("StartGettingEntries", BindingFlags.Static | BindingFlags.Public);
            MethodInfo end = logEntries.GetMethod("EndGettingEntries", BindingFlags.Static | BindingFlags.Public);
            MethodInfo getEntry = logEntries.GetMethod("GetEntryInternal", BindingFlags.Static | BindingFlags.Public);
            FieldInfo messageField = logEntry.GetField("message", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo modeField = logEntry.GetField("mode", BindingFlags.Instance | BindingFlags.Public);

            var sb = new StringBuilder();
            int count = (int)start.Invoke(null, null);
            object entry = Activator.CreateInstance(logEntry);
            for (int i = 0; i < count; i++)
            {
                getEntry.Invoke(null, new object[] { i, entry });
                int mode = (int)modeField.GetValue(entry);
                string kind = (mode & (1 | 2 | 16 | 64 | 256 | 2048 | 8192 | 131072 | 1048576)) != 0 ? "ERROR"
                            : (mode & (128 | 512 | 4096 | 524288)) != 0 ? "WARNING" : "LOG";
                sb.AppendLine($"===== [{kind}] (mode {mode})");
                sb.AppendLine((string)messageField.GetValue(entry));
            }
            end.Invoke(null, null);

            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "ConsoleDump.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString());
        }
        catch (Exception e)
        {
            Debug.LogWarning("ConsoleDump failed: " + e.Message);
        }
    }
}
#endif
