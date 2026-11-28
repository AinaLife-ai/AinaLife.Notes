using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.QChat;
using Microsoft.Extensions.Logging;

namespace AinaLife.Notes;

public class NotesConfig
{
    [DisplayName("自动纸条最小间隔（小时）")]
    [Description("自动纸条的最小间隔，与最大间隔构成随机范围，填 0 表示关闭自动纸条")]
    public double AutoIntervalMinHours { get; set; } = 2;

    [DisplayName("自动纸条最大间隔（小时）")]
    [Description("自动纸条的最大间隔，与最小间隔构成随机范围，填 0 表示关闭自动纸条")]
    public double AutoIntervalMaxHours { get; set; } = 5;

    [DisplayName("最大纸条数量")]
    [Description("纸条最多保留多少张，超出自动丢弃最旧的")]
    public int MaxNotes { get; set; } = 100;

    [DisplayName("纸条发送类型")]
    [Description("纸条渲染成便条图片后发送到哪：Group=群聊，Private=私聊，None=仅存档不发送")]
    public string AutoSendType { get; set; } = "None";

    [DisplayName("纸条发送目标")]
    [Description("纸条图片发送目标：群号或QQ号，配合发送类型使用，填 0 表示不发送")]
    public long AutoSendTargetId { get; set; }

    [DisplayName("便条签名")]
    [Description("便条图片右下角的手写签名")]
    public string Signature { get; set; } = "爱奈丽";

    [DisplayName("纸条卡片样式")]
    [Description("Random=随机多主题（夜间偏向晚安星夜），Classic=暖米活页，Sakura=樱粉信笺，Matcha=晨露抹茶，Starry=晚安星夜")]
    public string CardTheme { get; set; } = "Random";
}

public class NoteItem
{
    public string Content { get; set; } = "";
    public string Time { get; set; } = "";
    public bool IsAuto { get; set; }
}

public class NotesState
{
    public List<NoteItem> Notes { get; set; } = new();
    public DateTime LastAutoTime { get; set; }
    public DateTime NextAutoTime { get; set; }
}

[Module("温柔纸条",
    "可以留纸条、查看纸条、删除纸条，还能每隔一段时间自动生成一张温柔纸条，并渲染成手写便条图片发送",
    defaultCategory: "AinaLife/实用")]
public class NotesModule(
    XmlFunctionCaller functionCaller,
    ILogger<NotesModule> logger,
    Interactor<NotesModule> interactor,
    StorageSystem storageSystem,
    ChatBot chatBot,
    QChatService? qChatService = null
) : ChatBehaviour, IConfigurable<NotesConfig>
{
    public NotesConfig Configuration { get; set; } = null!;

    // 匹配成对或未闭合的 HTML/思考注释块，避免内部规划文本被印到纸条上
    static readonly Regex ClosedCommentRegex = new(@"<!--[\s\S]*?-->", RegexOptions.Compiled);
    static readonly Regex UnclosedCommentRegex = new(@"<!--[\s\S]*$", RegexOptions.Compiled);
    static readonly Regex SpeakTagRegex = new(@"<speak\b[^>]*>([\s\S]*?)</speak\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex PairedXmlBlockRegex = new(@"<([A-Za-z_][A-Za-z0-9_.-]*)\b[^>]*>[\s\S]*?</\1\s*>", RegexOptions.Compiled);
    static readonly Regex SingleXmlTagRegex = new(@"</?[A-Za-z_][A-Za-z0-9_.-]*(?:\s+[^>]*)?/?>", RegexOptions.Compiled);
    static readonly Regex TrailingBrokenTagRegex = new(@"<[A-Za-z_][A-Za-z0-9_.-]*\b[^>]*$", RegexOptions.Compiled);
    static readonly Regex MultiBlankLineRegex = new(@"\n{2,}", RegexOptions.Compiled);

    readonly object stateLock = new();
    int generating;
    long addNoteCounter;

    NotesState State { get; set; } = new();

    [XmlFunction(FunctionMode.OneShot)]
    [Description("留下一张纸条（可以是给用户的温柔话、提醒、心情、待办等），会保存到纸条列表")]
    public async Task AddNote([Description("纸条内容")] string content)
    {
        string trimmed = SanitizeNoteContent(content);
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new Exception("纸条内容不能为空");

        if (trimmed.Length > 200)
            trimmed = trimmed[..200];

        Interlocked.Increment(ref addNoteCounter);

        lock (stateLock)
        {
            State.Notes.Insert(0, new NoteItem
            {
                Content = trimmed,
                Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                IsAuto = false
            });
            TrimNotesLocked();
            SaveStateLocked();
        }

        interactor.Poke($"已留好一张纸条：{trimmed}");
        await TryRenderAndSendAsync(trimmed, false);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查看当前所有纸条，返回带序号的列表")]
    public Task<string> ListNotes()
    {
        lock (stateLock)
        {
            if (State.Notes.Count == 0)
                return Task.FromResult("还没有纸条，可以用 AddNote 留一张");

            return Task.FromResult(string.Join("\n",
                State.Notes.Select((NoteItem n, int i) => $"{i + 1}. [{n.Time}] {n.Content}")));
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("删除第几张纸条，序号从 1 开始（可用 ListNotes 查看序号）")]
    public Task DeleteNote([Description("纸条序号，从 1 开始")] int index)
    {
        NoteItem removed;
        lock (stateLock)
        {
            if (index < 1 || index > State.Notes.Count)
                throw new Exception($"纸条序号无效，当前共有 {State.Notes.Count} 张纸条");

            removed = State.Notes[index - 1];
            State.Notes.RemoveAt(index - 1);
            SaveStateLocked();
        }

        interactor.Poke($"已删除纸条：{removed.Content}");
        return Task.CompletedTask;
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("清空所有纸条")]
    public Task ClearNotes()
    {
        int count;
        lock (stateLock)
        {
            count = State.Notes.Count;
            State.Notes.Clear();
            SaveStateLocked();
        }

        interactor.Poke(count > 0 ? $"已清空 {count} 张纸条" : "纸条本来就是空的");
        return Task.CompletedTask;
    }

    protected override Task OnAwake()
    {
        lock (stateLock)
        {
            // 5.0.0 改为按角色 StorageKey 隔离存储；从 4.x 升级时自动迁移旧的全局 Notes/state。
            NotesState? loaded = storageSystem.GetObject<NotesState>(GetStatePath());
            if (loaded == null)
            {
                loaded = storageSystem.GetObject<NotesState>("Notes/state");
                if (loaded != null)
                    State = loaded;
            }
            State = loaded ?? new NotesState();

            if (State.NextAutoTime == default && State.LastAutoTime != default)
            {
                double fallbackHours = Configuration.AutoIntervalMaxHours > 0 ? Configuration.AutoIntervalMaxHours : 3;
                State.NextAutoTime = State.LastAutoTime.AddHours(fallbackHours);
            }

            // 刚从旧路径迁移过来的状态立即写回新路径，后续启动直接命中新路径。
            if (loaded != null && storageSystem.GetObject<NotesState>(GetStatePath()) == null)
                SaveStateLocked();
        }

        XmlHandler xmlHandler = new(this)
        {
            Description = "温柔纸条服务：可以留纸条、查看纸条、删除纸条，并支持自动生成温柔纸条（AI 自主生成内容，可渲染成多主题手写便条图片发送）。",
            Explanation = "AddNote 留纸条；ListNotes 查看；DeleteNote 删除；ClearNotes 清空。自动纸条间隔、卡片样式与发送目标由模块配置控制。"
        };
        functionCaller.RegisterHandler(xmlHandler,
            DocumentMode.Implicit,
            cancellationToken: DestroyCancellationToken);

        return Task.CompletedTask;
    }

    protected override async Task OnUpdate()
    {
        if (IsAutoEnabled() == false)
            return;

        DateTime now = DateTime.Now;
        lock (stateLock)
        {
            if (State.NextAutoTime != default && now < State.NextAutoTime)
                return;
        }

        if (Interlocked.CompareExchange(ref generating, 1, 0) != 0)
            return;

        try
        {
            lock (stateLock)
            {
                if (State.NextAutoTime != default && now < State.NextAutoTime)
                    return;

                State.NextAutoTime = RollNextTime(now);
                SaveStateLocked();
            }

            long addCountBefore = Interlocked.Read(ref addNoteCounter);

            string prompt =
                "[消息来源(温柔纸条)]现在到了生成自动温柔纸条的时间。" +
                "请只直接回复一句给用户的暖心话纯文本（控制在50字以内，像\"记得喝水呀，你的嗓子会感谢你的\"这样自然的口吻）。" +
                "严禁调用任何工具（包括 AddNote），严禁输出 <!-- 思考注释 --> 或任何 XML 标签，不要解释或寒暄。";

            ChatResult result = await chatBot.ChatAsync(prompt, breakLast: false);
            if (DestroyCancellationToken.IsCancellationRequested)
                return;

            if (result.Exception != null)
            {
                logger.LogWarning(result.Exception, "自动纸条生成失败");
                return;
            }

            if (Interlocked.Read(ref addNoteCounter) != addCountBefore)
            {
                logger.LogInformation("自动纸条已通过 AddNote 工具完成，跳过重复保存与发送");
                return;
            }

            string content = SanitizeNoteContent(result.AIMessage ?? "");
            if (string.IsNullOrWhiteSpace(content))
            {
                logger.LogWarning("自动纸条清洗后内容为空（可能仅含注释或工具标签），已跳过本次");
                return;
            }

            if (content.Length > 200)
                content = content[..200];

            lock (stateLock)
            {
                State.LastAutoTime = DateTime.Now;
                State.Notes.Insert(0, new NoteItem
                {
                    Content = content,
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    IsAuto = true
                });
                TrimNotesLocked();
                SaveStateLocked();
            }

            interactor.Poke($"已自动生成一张温柔纸条并保存：{content}");
            await TryRenderAndSendAsync(content, true);
        }
        finally
        {
            Interlocked.Exchange(ref generating, 0);
        }
    }

    protected override Task OnDestroy()
    {
        return Task.CompletedTask;
    }

    /// <summary>清洗纸条正文：剥离思考注释与 XML 工具调用标签，仅保留面向用户的纯文本。</summary>
    public static string SanitizeNoteContent(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";

        string text = raw.Replace("\r\n", "\n").Replace("\r", "\n");
        text = ClosedCommentRegex.Replace(text, "");
        text = UnclosedCommentRegex.Replace(text, "");
        text = SpeakTagRegex.Replace(text, "$1");

        for (int i = 0; i < 4; i++)
        {
            string next = PairedXmlBlockRegex.Replace(text, "");
            if (next == text)
                break;
            text = next;
        }

        text = SingleXmlTagRegex.Replace(text, "");
        text = TrailingBrokenTagRegex.Replace(text, "");
        text = MultiBlankLineRegex.Replace(text, "\n");
        text = text.Trim();

        if (text.Length >= 2)
        {
            bool hasPairedQuotes =
                (text[0] == '"' && text[^1] == '"') ||
                (text[0] == '\'' && text[^1] == '\'') ||
                (text[0] == '“' && text[^1] == '”') ||
                (text[0] == '「' && text[^1] == '」');
            if (hasPairedQuotes)
                text = text[1..^1].Trim();
        }

        return text;
    }

    string GetStatePath()
    {
        string key = Character?.StorageKey ?? "";
        return string.IsNullOrWhiteSpace(key) ? "Notes/state" : $"{key}/Notes/state";
    }

    string GetImagesDirectory()
    {
        string key = Character?.StorageKey ?? "";
        return string.IsNullOrWhiteSpace(key)
            ? Path.Combine(AlifePath.StorageFolderPath, "Notes", "Images")
            : Path.Combine(AlifePath.StorageFolderPath, key, "Notes", "Images");
    }

    bool IsAutoEnabled()
    {
        return Configuration.AutoIntervalMinHours > 0 && Configuration.AutoIntervalMaxHours > 0;
    }

    async Task TryRenderAndSendAsync(string content, bool isAuto)
    {
        if (Configuration.AutoSendTargetId <= 0)
            return;

        string typeText = (Configuration.AutoSendType ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(typeText) || typeText == "none")
            return;

        OneBotMessageType sendType;
        if (typeText == "private")
            sendType = OneBotMessageType.Private;
        else if (typeText == "group")
            sendType = OneBotMessageType.Group;
        else
        {
            logger.LogWarning("未知的纸条发送类型配置：{SendType}，已跳过发送", Configuration.AutoSendType);
            return;
        }

        if (qChatService == null)
        {
            logger.LogWarning("未启用 QQ 聊天模块，无法发送纸条图片");
            return;
        }

        try
        {
            string imagePath = RenderNoteImage(content, isAuto);
            await qChatService.QImage(sendType, Configuration.AutoSendTargetId, imagePath);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "纸条图片渲染或发送失败");
        }
    }

    string RenderNoteImage(string content, bool isAuto)
    {
        string dir = GetImagesDirectory();
        Directory.CreateDirectory(dir);
        string uniqueSuffix = Guid.NewGuid().ToString("N")[..6];
        string file = Path.Combine(dir, $"note_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{uniqueSuffix}.png");

        string signature = string.IsNullOrWhiteSpace(Configuration.Signature)
            ? (string.IsNullOrWhiteSpace(Character?.Name) ? "爱奈丽" : Character.Name.Trim())
            : Configuration.Signature.Trim();

        NoteCardRenderer.RenderToFile(content, isAuto, signature, Configuration.CardTheme, file);
        CleanupOldImages(dir);
        return file;
    }

    void CleanupOldImages(string dir)
    {
        try
        {
            int keepCount = Math.Max(Configuration.MaxNotes > 0 ? Configuration.MaxNotes : 100, 20);
            FileInfo[] files = new DirectoryInfo(dir)
                .GetFiles("note_*.png")
                .OrderByDescending((FileInfo f) => f.LastWriteTimeUtc)
                .ToArray();

            for (int i = keepCount; i < files.Length; i++)
                files[i].Delete();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "清理过期纸条图片失败");
        }
    }

    DateTime RollNextTime(DateTime now)
    {
        double min = Configuration.AutoIntervalMinHours;
        double max = Configuration.AutoIntervalMaxHours;
        if (min <= 0 || max <= 0)
            return DateTime.MaxValue;
        if (min > max)
            min = max;

        double hours = min + Random.Shared.NextDouble() * (max - min);
        return now.AddHours(hours);
    }

    void TrimNotesLocked()
    {
        if (Configuration.MaxNotes > 0 && State.Notes.Count > Configuration.MaxNotes)
            State.Notes.RemoveRange(Configuration.MaxNotes, State.Notes.Count - Configuration.MaxNotes);
    }

    void SaveStateLocked()
    {
        try
        {
            storageSystem.SetObject(GetStatePath(), State);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "纸条状态保存失败");
        }
    }
}
