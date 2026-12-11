using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public class GitExtension : EditorWindow
{
    #region ContextMenu
    private const string git_AddPathMenu = "Git/Commands/Add";
    private const string git_CommitPathMenu = "Git/Commands/Commit";
    private const string git_UpdatePathMenu = "Git/Commands/Update";
    private const string git_RevertPathMenu = "Git/Commands/Revert";
    private const string git_DiscardPathMenu = "Git/Commands/Discard";
    private const string git_BrowserPathMenu = "Git/Commands/Browser";

    private const string TortoiseGitProcPath = "C:\\Program Files\\TortoiseGit\\bin\\TortoiseGitProc.exe";

    #region add
    [MenuItem(git_AddPathMenu, false, 11)]
    static void OnAddClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:add /path:\"{rootPath}\"");
        }
        else
        {
            // git add -A: индексирует новые, изменённые и удалённые файлы
            string output;
            RunGit("add -A", "git add", out output);
        }
    }
    [MenuItem(git_AddPathMenu, true)]
    static bool CanUseAdd()
    {
        return CanUseGitWork();
    }
    #endregion

    #region commit
    [MenuItem(git_CommitPathMenu, false, 12)]
    static void OnCommitClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:commit /path:\"{rootPath}\"");
        }
        else
        {
            // Запасной режим: встроенное окно коммита с выбором файлов и комментарием
            GitCommitWindow.Open(null);
        }
    }
    [MenuItem(git_CommitPathMenu, true)]
    static bool CanUseCommit()
    {
        return CanUseGitWork();
    }
    void OnCommitSelectedFileClick()
    {
        List<string> files = GetSelectedFilePaths();
        if (files.Count == 0) return;

        if (CanUseTortoiseGit())
        {
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:commit /path:\"{string.Join("*", files)}\"");
        }
        else
        {
            GitCommitWindow.Open(new HashSet<string>(files));
        }
    }
    #endregion

    #region update
    [MenuItem(git_UpdatePathMenu, false, 13)]
    static void OnUpdateClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            // В git аналогом svn update является pull
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:pull /path:\"{rootPath}\"");
        }
        else
        {
            string output;
            RunGit("pull", "git pull", out output);
        }
    }
    [MenuItem(git_UpdatePathMenu, true)]
    static bool CanUseUpdate()
    {
        return CanUseGitWork();
    }
    #endregion

    #region revert
    [MenuItem(git_RevertPathMenu, false, 24)]
    static void OnRevertClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:revert /path:\"{rootPath}\"");
        }
        else
        {
            // Откат незакоммиченных изменений всех отслеживаемых файлов
            if (EditorUtility.DisplayDialog("Git Revert",
                "Откатить ВСЕ незакоммиченные изменения отслеживаемых файлов?\nНовые (untracked) файлы затронуты не будут.",
                "Откатить", "Отмена"))
            {
                string output;
                RunGit("checkout -- .", "git revert all", out output);
            }
        }
    }
    [MenuItem(git_RevertPathMenu, true)]
    static bool CanUseRevert()
    {
        return CanUseGitWork();
    }
    void OnRevertSelectedFileClick()
    {
        List<string> files = GetSelectedFilePaths();
        if (files.Count == 0) return;

        if (CanUseTortoiseGit())
        {
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:revert /path:\"{string.Join("*", files)}\"");
        }
        else
        {
            if (EditorUtility.DisplayDialog("Git Revert",
                "Откатить незакоммиченные изменения выбранных файлов?\n" + string.Join("\n", files),
                "Откатить", "Отмена"))
            {
                var sb = new StringBuilder("checkout --");
                foreach (var f in files) sb.Append(' ').Append(EscapeArg(f));
                string output;
                RunGit(sb.ToString(), "git revert selected", out output);
            }
        }
    }
    #endregion

    #region discard
    [MenuItem(git_DiscardPathMenu, false, 23)]
    static void OnDiscardClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:revert /path:\"{rootPath}\"");
        }
        else
        {
            DiscardSelectedFallback();
        }
    }
    [MenuItem(git_DiscardPathMenu, true)]
    static bool CanUseDiscard()
    {
        return CanUseGitWork();
    }

    /// <summary>Отменяет незакоммиченные изменения выбранных файлов.
    /// Отличие от Revert: новые (untracked) файлы не только не коммитятся, но и удаляются физически.</summary>
    static void DiscardSelectedFallback()
    {
        List<string> files = GetSelectedFilePaths();
        if (files.Count == 0) return;

        // Запрашиваем статус только выбранных путей, чтобы разделить отслеживаемые и новые
        var statusArgs = new StringBuilder("status --porcelain=v1 -z -uall --");
        foreach (var f in files) statusArgs.Append(' ').Append(EscapeArg(f));
        string raw = GitOutput(statusArgs.ToString());
        if (raw == null) return;

        List<string> tracked = new List<string>();   // изменённые/удалённые отслеживаемые файлы — откат
        List<string> untracked = new List<string>(); // новые файлы — физическое удаление
        foreach (var token in raw.Split('\0'))
        {
            if (string.IsNullOrEmpty(token)) continue;
            if (token.Length > 3 && token[2] == ' ')
            {
                if (token[0] == '?')
                    untracked.Add(token.Substring(3));
                else
                    tracked.Add(token.Substring(3));
            }
        }

        if (tracked.Count == 0 && untracked.Count == 0)
        {
            EditorUtility.DisplayDialog("Git Discard", "У выбранных файлов нет незакоммиченных изменений.", "OK");
            return;
        }

        string message = "Отменить незакоммиченные изменения выбранных файлов?";
        if (tracked.Count > 0)
            message += "\n\nБудут откачены (изменения потеряны):\n" + string.Join("\n", tracked);
        if (untracked.Count > 0)
            message += "\n\nБудут удалены безвозвратно (новые файлы):\n" + string.Join("\n", untracked);
        if (!EditorUtility.DisplayDialog("Git Discard", message, "Discard", "Отмена")) return;

        string output;
        if (tracked.Count > 0)
        {
            var checkoutArgs = new StringBuilder("checkout --");
            foreach (var f in tracked) checkoutArgs.Append(' ').Append(EscapeArg(f));
            RunGit(checkoutArgs.ToString(), "git discard (checkout)", out output);
        }
        if (untracked.Count > 0)
        {
            var cleanArgs = new StringBuilder("clean -f --");
            foreach (var f in untracked) cleanArgs.Append(' ').Append(EscapeArg(f));
            RunGit(cleanArgs.ToString(), "git discard (clean)", out output);
        }
        AssetDatabase.Refresh();
    }
    #endregion

    #region browser
    [MenuItem(git_BrowserPathMenu, false, 25)]
    static void OnBrowserClick()
    {
        if (CanUseTortoiseGit())
        {
            var rootPath = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(TortoiseGitProcPath, $"/command:repobrowser /path:\"{rootPath}\"");
        }
        else
        {
            // Запасной вариант: gitk, если установлен, иначе показываем URL репозитория
            try
            {
                System.Diagnostics.Process.Start("gitk");
            }
            catch
            {
                string output;
                if (RunGit("remote get-url origin", "git remote", out output) && !string.IsNullOrEmpty(output))
                    EditorUtility.DisplayDialog("Git Repo Browser",
                        "gitk не найден.\nURL репозитория:\n" + output, "OK");
                else
                    EditorUtility.DisplayDialog("Git Repo Browser",
                        "gitk не найден. Установите TortoiseGit или gitk (входит в Git for Windows).", "OK");
            }
        }
    }
    [MenuItem(git_BrowserPathMenu, true)]
    static bool CanUseBrowser()
    {
        return CanUseGitWork();
    }
    #endregion


    static bool CanUseTortoiseGit()
    {
        return File.Exists(TortoiseGitProcPath);
    }
    static bool CanUseGitWork()
    {
        // Проект связан с git-репозиторием, если есть .git:
        // в корне проекта, на уровень выше или выше по дереву каталогов
        // (папка обычного репозитория или файл для worktree/сабмодуля).
        // Сам git тоже ищет репозиторий вверх по дереву, так что команды будут работать.
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var gitPath = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
                return true;
            dir = dir.Parent;
        }
        return false;
    }

    static List<string> GetSelectedFilePaths()
    {
#if UNITY_2019
        if (Selection.objects.Length == 0) return new List<string>();
#elif UNITY_2020_1_OR_NEWER
        if (Selection.count == 0) return new List<string>(); 
#endif
        List<string> files = new List<string>();
#if UNITY_2019
        for (int i = 0; i < Selection.objects.Length; i++)
#elif UNITY_2020_1_OR_NEWER
        for (int i = 0; i < Selection.count; i++) 
#endif
        {
            string path = AssetDatabase.GetAssetPath(Selection.objects[i]);
            if (File.Exists(path))
            {
                files.Add(new FileInfo(path).FullName);
                files.Add(new FileInfo(path).FullName + ".meta");
            }
        }
        return files;
    }

    /// <summary>Запускает git и возвращает true при успехе (код выхода 0). Вывод пишется в консоль Unity.</summary>
    public static bool RunGit(string arguments, string logName, out string output)
    {
        int exitCode;
        output = GitOutput(arguments, out exitCode);
        if (output == null) return false;
        bool ok = exitCode == 0;
        UnityEngine.Debug.Log("[Git] " + logName + (string.IsNullOrEmpty(output)
            ? (ok ? ": ok" : ": завершён с кодом " + exitCode)
            : (ok ? ":\n" + output : ":\n" + output + "\n(код выхода " + exitCode + ")")));
        return ok;
    }

    /// <summary>Запускает git и возвращает объединённый вывод или null при ошибке запуска.</summary>
    public static string GitOutput(string arguments)
    {
        int exitCode;
        return GitOutput(arguments, out exitCode);
    }

    static string GitOutput(string arguments, out int exitCode)
    {
        exitCode = -1;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                // Закрываем stdin сразу после старта: git не будет висеть в ожидании ввода (например, пароля)
                RedirectStandardInput = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                // Пути из git status указаны относительно корня репозитория,
                // поэтому все команды выполняем от корня, а не от папки проекта
                WorkingDirectory = GetGitRoot()
            };
            using (var process = Process.Start(psi))
            {
                // Оба потока читаем параллельно, построчно.
                // Последовательное ReadToEnd вызывает deadlock: при переполнении буфера stderr
                // (например, прогресс push) git блокируется на записи, и чтение никогда не завершается.
                var stdOutBuilder = new StringBuilder();
                var stdErrBuilder = new StringBuilder();
                process.OutputDataReceived += (s, e) => { if (e.Data != null) stdOutBuilder.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) stdErrBuilder.AppendLine(e.Data); };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                process.StandardInput.Close();

                bool exited = process.WaitForExit(300000); // до 5 минут на push больших проектов
                if (!exited)
                {
                    process.Kill();
                    exitCode = -2;
                    return "git не ответил за 5 минут, процесс остановлен: " + arguments;
                }
                process.WaitForExit(); // даём асинхронным обработчикам дочитать буферы
                exitCode = process.ExitCode;
                // Trim() без аргументов здесь нельзя: запись " M путь" начинается с пробела,
                // и его срезание ломает разбор -z (файл исчезает из списка).
                // Убираем только переносы строк, добавленные AppendLine.
                return (stdOutBuilder.ToString() + stdErrBuilder.ToString()).Trim('\r', '\n');
            }
        }
        catch (System.Exception e)
        {
            EditorUtility.DisplayDialog("Git",
                "Не удалось запустить git. Убедитесь, что Git установлен и доступен в PATH,\nлибо установите TortoiseGit.\n\n" + e.Message,
                "OK");
            return null;
        }
    }

    /// <summary>Корень git-репозитория для команд. Ищем .git от папки проекта вверх до корня диска
    /// и берём САМЫЙ ВЕРХНИЙ найденный: если в самом проекте есть вложенный .git, команды и статус
    /// должны охватывать и корень проекта (Packages, ProjectSettings), и родительские папки Assets.
    /// При неудаче — текущая директория проекта.</summary>
    public static string GetGitRoot()
    {
        string found = null;
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var gitPath = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
                found = dir.FullName; // запоминаем, но продолжаем вверх — нужен самый верхний репозиторий
            dir = dir.Parent;
        }
        return found ?? Directory.GetCurrentDirectory();
    }

    /// <summary>Кавычка аргумента для командной строки Windows.</summary>
    public static string EscapeArg(string s)
    {
        s = s.Replace("\"", "\\\"");
        if (s.EndsWith("\\")) s += "\\";
        return "\"" + s + "\"";
    }
    #endregion

    #region window
    [MenuItem("Git/GUI Window", false, 0)]
    static void OnShowUI()
    {
        GetWindow<GitExtension>(true, "Git");
    }
    #endregion

    bool SomeSelectedFileExist()
    {
#if UNITY_2019
        if (Selection.objects.Length == 0) return false;
#elif UNITY_2020_1_OR_NEWER
        if (Selection.count == 0) return false; 
#endif
        {
#if UNITY_2019
            for (int i = 0; i < Selection.objects.Length; i++)
#elif UNITY_2020_1_OR_NEWER
            for (int i = 0; i < Selection.count; i++) 
#endif
            {
                if (File.Exists(AssetDatabase.GetAssetPath(Selection.objects[i])))
                    return true;
            }
        }
        return false;
    }
    private void OnGUI()
    {
        if (!CanUseGitWork())
        {
            EditorGUILayout.HelpBox("Unity проект не связан с git-репозиторием: в корне проекта не найден .git", MessageType.Error);
            return;
        }
        if (!CanUseTortoiseGit())
        {
            EditorGUILayout.HelpBox("TortoiseGit не найден — используется встроенный режим (git из PATH).\nCommit откроет окно с выбором файлов и вводом комментария.", MessageType.Info);
        }
        EditorGUILayout.LabelField("Репозиторий: " + GetGitRoot(), EditorStyles.miniLabel);
        if (EditorSceneManager.GetActiveScene().isDirty)
        {
            GUI.enabled = false;
            EditorGUILayout.HelpBox("Сохраните сцену перед коммитом в Git", MessageType.Warning);
        }
        else GUI.enabled = true;
        if (GUILayout.Button("Add"))
            OnAddClick();
        if (GUILayout.Button("Commit"))
            OnCommitClick();
        if (GUILayout.Button("Update (pull)"))
            OnUpdateClick();
        EditorGUILayout.Separator();

        if (GUILayout.Button("Revert all"))
            OnRevertClick();
        if (GUILayout.Button("Repo browser"))
            OnBrowserClick();

        EditorGUILayout.Separator();
        GUI.enabled |= Selection.activeObject != null && SomeSelectedFileExist();

        if (GUILayout.Button("Commit selected"))
            OnCommitSelectedFileClick();

        if (GUILayout.Button("Revert selected"))
            OnRevertSelectedFileClick();

        EditorGUILayout.Separator();

        if (GUILayout.Button("Discard selected"))
            OnDiscardClick();
    }
}

/// <summary>
/// Запасное окно коммита (аналог диалога TortoiseGit):
/// список изменённых файлов с галочками, поле комментария, Commit.
/// Используется, когда TortoiseGit не установлен.
/// </summary>
public class GitCommitWindow : EditorWindow
{
    class GitFile
    {
        public string Path;
        public string Status;
        public bool Selected;
    }

    List<GitFile> files = new List<GitFile>();
    HashSet<string> filter;
    Vector2 scroll;
    string message = "";
    bool pushAfterCommit = false;

    /// <summary>filterPaths — пути (полные), которые нужно предвыбрать, или null для выбора вручную.</summary>
    public static void Open(HashSet<string> filterPaths)
    {
        var window = GetWindow<GitCommitWindow>(true, "Git Commit");
        window.filter = filterPaths;
        window.minSize = new Vector2(520, 480);
        window.Refresh();
    }

    void Refresh()
    {
        files.Clear();
        string raw = GitExtension.GitOutput("status --porcelain=v1 -z -uall");
        if (raw == null) return;

        // Формат -z: записи разделены \0, пути не экранируются.
        // Запись: "XY путь" — отделяем статус по первым двум символам, а НЕ по Split(' '):
        // путь может содержать пробелы (например "Детские игровые"), а у переименований
        // после нового пути идёт исходный путь отдельной записью — её пропускаем.
        foreach (var token in raw.Split('\0'))
        {
            if (string.IsNullOrEmpty(token)) continue;
            if (token.Length > 3 && token[2] == ' ')
            {
                var f = new GitFile
                {
                    Status = token.Substring(0, 2),
                    Path = token.Substring(3)
                };
                f.Selected = filter == null || filter.Contains(new FileInfo(f.Path).FullName);
                files.Add(f);
            }
            // остальные токены — исходные пути переименований, пропускаем
        }
    }

    void Commit()
    {
        var selected = files.FindAll(f => f.Selected);
        if (selected.Count == 0) return;

        var addArgs = new StringBuilder("add --");
        foreach (var f in selected) addArgs.Append(' ').Append(GitExtension.EscapeArg(f.Path));
        string addOutput;
        if (!GitExtension.RunGit(addArgs.ToString(), "git add", out addOutput)) return;

        string escapedMessage = message.Replace("\"", "\\\"");
        string commitOutput;
        if (!GitExtension.RunGit($"commit -m \"{escapedMessage}\" -- " +
            string.Join(" ", selected.ConvertAll(f => GitExtension.EscapeArg(f.Path))),
            "git commit", out commitOutput)) return;

        if (pushAfterCommit)
        {
            string pushOutput;
            GitExtension.RunGit("push", "git push", out pushOutput);
        }

        Refresh();
    }

    /// <summary>Построчный Discard: откат изменений к последнему коммиту или удаление нового файла.
    /// Для отслеживаемых файлов Discard и Revert совпадают, для новых (?? и A) файл физически удаляется.
    /// Статус A считается новым файлом, эквивалентным ?? (правка пользователя).
    /// Возвращает true при успехе; обновление списка отложено до конца OnGUI (флаг isBreak):
    /// менять коллекцию files прямо во время отрисовки нельзя — упадёт layout GUI.</summary>
    bool DiscardFile(GitFile f)
    {
        string trimmed = f.Status.Trim();
        bool isNewFile = trimmed == "??" || trimmed.StartsWith("A");
        string action = isNewFile
            ? "Удалить новый файл безвозвратно?"
            : "Отменить незакоммиченные изменения файла?";
        if (!EditorUtility.DisplayDialog("Git Discard", action + "\n" + f.Path, "Discard", "Отмена"))
            return false;

        // checkout HEAD сбрасывает и индекс, и рабочую копию к последнему коммиту.
        // ?? — clean (файл не в индексе); A — rm -f (файл уже в индексе, clean его не тронет)
        string arguments;
        if (trimmed == "??")
            arguments = "clean -f -- " + GitExtension.EscapeArg(f.Path);
        else if (trimmed.StartsWith("A"))
            arguments = "rm -f -- " + GitExtension.EscapeArg(f.Path);
        else
            arguments = "checkout HEAD -- " + GitExtension.EscapeArg(f.Path);
        string output;
        if (GitExtension.RunGit(arguments,
            isNewFile ? "git discard (remove new)" : "git discard (checkout)", out output))
            return true;
        return false;
    }

    /// <summary>Цвета статусов: M — оранжевый, ?? и A — голубой (новые файлы), D — красный, R — зелёный, U — коричневый.
    /// Примечание пользователя: статус A (новый файл, добавленный в индекс) считается эквивалентным ??.
    /// Правка пользователя: status.Trim() и обработка A как ??.</summary>
    static Color ColorForStatus(string status)
    {
        status = status.Trim();
        if (status.Contains("U")) return new Color(0.55f, 0.35f, 0.1f); // коричневый
        if (status == "??" || status == "A") return new Color(0.4f, 0.75f, 1f);          // голубой
        if (status.Contains("D")) return new Color(0.9f, 0.25f, 0.2f);  // красный
        if (status.Contains("R")) return new Color(0.3f, 0.8f, 0.3f);   // зелёный
        if (status.Contains("M")) return new Color(1f, 0.6f, 0.1f);     // оранжевый
        return EditorStyles.miniLabel.normal.textColor;
    }

    static GUIStyle StatusStyle(string status)
    {
        var style = new GUIStyle(EditorStyles.miniLabel);
        style.normal.textColor = ColorForStatus(status);
        return style;
    }

    /// <summary>Выделяет и подсвечивает файл в окне Project (Ping).</summary>
    static void PingAsset(string repoPath)
    {
        string assetPath = ToAssetPath(repoPath);
        var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
        if (asset != null)
            EditorGUIUtility.PingObject(asset);
        else
            UnityEngine.Debug.LogWarning("[Git] Не удалось найти ассет: " + assetPath);
    }

    /// <summary>Преобразует путь относительно корня репозитория в путь ассета Unity.
    /// Пример: Grinvich/Assets/Resources/Screens/GalleryScreen.prefab → Assets/Resources/Screens/GalleryScreen.prefab</summary>
    static string ToAssetPath(string repoPath)
    {
        int idx = repoPath.IndexOf("Assets/");
        return idx >= 0 ? repoPath.Substring(idx) : repoPath;
    }

    /// <summary>Расшифровка кода статуса из git status (porcelain v1) на русском.</summary>
    static string StatusText(string status)
    {
        switch (status)
        {
            case "??": return "новый файл (не отслеживается)";
            case "!!": return "игнорируется (.gitignore)";
            case "M ": return "изменён";
            case " M": return "изменён";
            case "MM": return "изменён, есть новые изменения";
            case "A ": return "новый файл";
            case "AM": return "новый файл, затем изменён";
            case "D ": return "удалён";
            case " D": return "удалён";
            case "R ": return "переименован";
            case "C ": return "скопирован";
        }
        if (status.Contains("U")) return "конфликт слияния";
        return status.Trim();
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("Репозиторий: " + GitExtension.GetGitRoot(), EditorStyles.miniLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Refresh", GUILayout.Width(80))) Refresh();
        if (GUILayout.Button("Select all", GUILayout.Width(90)))
            files.ForEach(f => f.Selected = true);
        if (GUILayout.Button("Deselect all", GUILayout.Width(100)))
            files.ForEach(f => f.Selected = false);
        GUILayout.FlexibleSpace();
        EditorGUILayout.LabelField("Файлов: " + files.Count, EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();

        if (files.Count == 0)
        {
            EditorGUILayout.HelpBox("Изменений нет — рабочая копия чистая.", MessageType.Info);
            return;
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        // Флаг отложенного обновления (правка пользователя): после Discard нельзя вызывать
        // Refresh() внутри цикла отрисовки — список files изменится во время layout GUI.
        bool isBreak = false;
        foreach (var f in files)
        {
            EditorGUILayout.BeginHorizontal();
            f.Selected = EditorGUILayout.Toggle(f.Selected, GUILayout.Width(20));
            EditorGUILayout.LabelField(new GUIContent(f.Status), StatusStyle(f.Status), GUILayout.Width(30));
            EditorGUILayout.LabelField(new GUIContent(StatusText(f.Status)), StatusStyle(f.Status), GUILayout.Width(190));
            // Клик по строке — выделяет файл в окне Project
            if (GUILayout.Button(f.Path, EditorStyles.miniLabel))
                PingAsset(f.Path);
            // Построчный Discard: откат отслеживаемых, удаление новых (untracked и A).
            // A считается новым файлом (равен ??), по семантике пользователя.
            if (!f.Status.Contains("U") && (f.Status.Contains("M") || f.Status.Contains("D") || f.Status.Contains("R") || f.Status == "??" || f.Status.Trim().StartsWith("A")))
            {
                if (GUILayout.Button("Discard", GUILayout.Width(64)))
                    isBreak = DiscardFile(f);
            }
            EditorGUILayout.EndHorizontal();
            if (isBreak)
                break;
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.LabelField("Commit message:");
        message = EditorGUILayout.TextArea(message, GUILayout.MinHeight(60));

        pushAfterCommit = EditorGUILayout.ToggleLeft("Push after commit", pushAfterCommit);

        bool sceneDirty = EditorSceneManager.GetActiveScene().isDirty;
        bool hasConflict = files.Exists(f => f.Status.Contains("U"));
        if (hasConflict)
        {
            GUI.enabled = false;
            EditorGUILayout.HelpBox("В списке есть конфликт слияния (U) — разрешите конфликт перед коммитом", MessageType.Error);
        }
        else if (sceneDirty)
        {
            GUI.enabled = false;
            EditorGUILayout.HelpBox("Сохраните сцену перед коммитом", MessageType.Warning);
        }
        else GUI.enabled = files.Exists(f => f.Selected) && !string.IsNullOrWhiteSpace(message);

        if (GUILayout.Button("Commit", GUILayout.Height(28)))
            Commit();

        GUI.enabled = true;

        // Отложенное обновление после Discard: конец OnGUI — безопасное место
        // для перечитывания статуса и перезагрузки ассетов
        if (isBreak)
        {
            AssetDatabase.Refresh();
            Refresh();
        }
    }
}
