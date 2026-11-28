using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace AinaLife.Notes;

/// <summary>单次便条渲染上下文，供各主题绘制函数共享布局与文本数据。</summary>
sealed class NoteCardContext
{
    public required Graphics Graphics { get; init; }
    public required FontFamily FontFamily { get; init; }
    public required StringFormat TextFormat { get; init; }
    public required RectangleF CardRect { get; init; }
    public required int CanvasWidth { get; init; }
    public required int CanvasHeight { get; init; }
    public required string Content { get; init; }
    public required string Signature { get; init; }
    public required bool IsAuto { get; init; }
    public required DateTime Timestamp { get; init; }

    public string DateDisplay => Timestamp.ToString("yyyy · MM · dd  HH:mm", CultureInfo.InvariantCulture);
    public string StampMonthDay => Timestamp.ToString("MMM dd", CultureInfo.InvariantCulture).ToUpperInvariant();
}

/// <summary>
/// 温柔纸条多主题 GDI+ 渲染器：零外部图片依赖，通过主题注册表解耦不同卡片风格。
/// </summary>
public static class NoteCardRenderer
{
    const int CanvasWidth = 780;
    const int CanvasHeight = 520;
    const float CardMargin = 26f;

    static readonly string[] DaylightThemes = { "Classic", "Sakura", "Matcha" };
    static readonly IReadOnlyDictionary<string, Action<NoteCardContext>> ThemeRenderers =
        new Dictionary<string, Action<NoteCardContext>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Classic"] = RenderClassic,
            ["Sakura"] = RenderSakura,
            ["Matcha"] = RenderMatcha,
            ["Starry"] = RenderStarry
        };

    static readonly IReadOnlyDictionary<string, string> ThemeAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Classic"] = "Classic",
            ["暖米活页"] = "Classic",
            ["经典"] = "Classic",
            ["Sakura"] = "Sakura",
            ["樱粉信笺"] = "Sakura",
            ["樱粉"] = "Sakura",
            ["Matcha"] = "Matcha",
            ["晨露抹茶"] = "Matcha",
            ["抹茶"] = "Matcha",
            ["Starry"] = "Starry",
            ["晚安星夜"] = "Starry",
            ["星夜"] = "Starry"
        };

    static readonly object lastThemeLock = new();
    static string lastRandomTheme = "";

    /// <summary>
    /// 根据配置与当前时段解析最终主题：
    /// Random/随机 模式下，22:00~次日 05:00 偏向晚安星夜（75%），白天在三套浅色手账中随机并尽量避免连抽重复。
    /// </summary>
    public static string ResolveTheme(string? configuredTheme, DateTime now)
    {
        string trimmed = (configuredTheme ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed) == false &&
            trimmed.Equals("Random", StringComparison.OrdinalIgnoreCase) == false &&
            trimmed != "随机" &&
            ThemeAliases.TryGetValue(trimmed, out string? mapped))
        {
            return mapped;
        }

        bool isNight = now.Hour >= 22 || now.Hour < 5;
        if (isNight)
        {
            // 夜间 75% 概率抽到晚安星夜，保留 25% 浅色小惊喜
            if (Random.Shared.NextDouble() < 0.75)
                return RecordLastTheme("Starry");

            return PickAvoidingRepeat(DaylightThemes);
        }

        return PickAvoidingRepeat(DaylightThemes);
    }

    /// <summary>将便条内容渲染为 PNG 文件，返回实际使用的主题名。</summary>
    public static string RenderToFile(
        string content,
        bool isAuto,
        string signature,
        string? configuredTheme,
        string outputPath,
        DateTime? timestamp = null)
    {
        DateTime now = timestamp ?? DateTime.Now;
        string themeKey = ResolveTheme(configuredTheme, now);
        Action<NoteCardContext> drawTheme = ThemeRenderers[themeKey];

        using Bitmap bitmap = new(CanvasWidth, CanvasHeight);
        using Graphics g = Graphics.FromImage(bitmap);
        using FontFamily fontFamily = CreateFontFamily();
        using StringFormat textFormat = new(StringFormat.GenericTypographic);
        textFormat.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        NoteCardContext ctx = new()
        {
            Graphics = g,
            FontFamily = fontFamily,
            TextFormat = textFormat,
            CardRect = new RectangleF(CardMargin, CardMargin, CanvasWidth - CardMargin * 2f, CanvasHeight - CardMargin * 2f),
            CanvasWidth = CanvasWidth,
            CanvasHeight = CanvasHeight,
            Content = content,
            Signature = signature,
            IsAuto = isAuto,
            Timestamp = now
        };

        drawTheme(ctx);
        bitmap.Save(outputPath, ImageFormat.Png);
        return themeKey;
    }

    static string PickAvoidingRepeat(string[] pool)
    {
        lock (lastThemeLock)
        {
            if (pool.Length <= 1)
                return pool[0];

            List<string> candidates = new(pool.Length);
            foreach (string name in pool)
            {
                if (name.Equals(lastRandomTheme, StringComparison.OrdinalIgnoreCase) == false)
                    candidates.Add(name);
            }

            string picked = candidates.Count > 0
                ? candidates[Random.Shared.Next(candidates.Count)]
                : pool[Random.Shared.Next(pool.Length)];
            lastRandomTheme = picked;
            return picked;
        }
    }

    static string RecordLastTheme(string theme)
    {
        lock (lastThemeLock)
        {
            lastRandomTheme = theme;
            return theme;
        }
    }

    // ================= 1. Classic · 暖米活页（经典精修版） =================
    static void RenderClassic(NoteCardContext ctx)
    {
        Graphics g = ctx.Graphics;
        RectangleF card = ctx.CardRect;

        g.Clear(Color.FromArgb(0xF1, 0xEC, 0xE2));
        DrawCardShadow(g, card, 14f, Color.FromArgb(24, 90, 72, 52));
        using (GraphicsPath cardPath = CreateRoundedRect(card, 14f))
        {
            using SolidBrush paper = new(Color.FromArgb(0xFF, 0xFB, 0xF1));
            using Pen border = new(Color.FromArgb(0xE8, 0xDF, 0xCE), 1.4f);
            g.FillPath(paper, cardPath);
            g.DrawPath(border, cardPath);
        }

        // 顶部手撕斜纹和纸胶带
        DrawWashiTape(g, ctx.CanvasWidth * 0.50f, card.Top + 4f, 152f, 28f, -2.5f,
            Color.FromArgb(165, 0xF4, 0xCE, 0xB8), Color.FromArgb(75, 0xFF, 0xFF, 0xFF));

        float lineStartY = card.Top + 106f;
        const float lineStep = 44f;
        using (Pen hPen = new(Color.FromArgb(0xC2, 0xDA, 0xF5), 1.4f))
        {
            for (float y = lineStartY; y <= card.Bottom - 68f; y += lineStep)
                g.DrawLine(hPen, card.Left + 52f, y, card.Right - 30f, y);
        }
        using (Pen vPen = new(Color.FromArgb(140, 0xEE, 0xA6, 0xA6), 1.4f))
            g.DrawLine(vPen, card.Left + 68f, card.Top + 26f, card.Left + 68f, card.Bottom - 26f);

        for (float y = lineStartY + 18f; y <= card.Bottom - 62f; y += lineStep)
            DrawBinderHole(g, card.Left + 30f, y, 7.5f, Color.FromArgb(0xF1, 0xEC, 0xE2));

        string title = ctx.IsAuto ? "温柔小纸条" : "小纸条";
        using Font titleFont = new(ctx.FontFamily, 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush titleBrush = new(Color.FromArgb(0x82, 0x61, 0x5B));
        float titleX = card.Left + 84f;
        float titleY = card.Top + 42f;
        g.DrawString(title, titleFont, titleBrush, titleX, titleY, ctx.TextFormat);
        float titleW = g.MeasureString(title, titleFont, int.MaxValue, ctx.TextFormat).Width;
        DrawRotatedHeart(g, titleX + titleW + 18f, titleY + 15f, 19f, -6f, Color.FromArgb(0xE8, 0x64, 0x79));

        DrawRotatedHeart(g, card.Right - 66f, card.Top + 62f, 38f, 10f, Color.FromArgb(0xEB, 0x67, 0x7B));
        DrawRotatedHeart(g, card.Right - 102f, card.Top + 76f, 20f, -14f, Color.FromArgb(170, 0xF2, 0x9A, 0xA8));

        DrawBodyLines(ctx, card.Left + 84f, lineStartY + lineStep - 35f,
            card.Width - 122f, lineStep, 5, 29f, Color.FromArgb(0x3F, 0x3A, 0x36));

        DrawFooter(ctx, card.Left + 84f, 46f,
            Color.FromArgb(0xA6, 0x99, 0x8A), Color.FromArgb(0x3D, 0x6B, 0xB8),
            Color.FromArgb(110, 0x3D, 0x6B, 0xB8));
    }

    // ================= 2. Sakura · 樱粉信笺（温柔花信版） =================
    static void RenderSakura(NoteCardContext ctx)
    {
        Graphics g = ctx.Graphics;
        RectangleF card = ctx.CardRect;

        g.Clear(Color.FromArgb(0xF5, 0xEB, 0xEE));
        DrawCardShadow(g, card, 16f, Color.FromArgb(26, 130, 74, 90));

        using (GraphicsPath cardPath = CreateRoundedRect(card, 16f))
        {
            using LinearGradientBrush bg = new(card,
                Color.FromArgb(0xFF, 0xFA, 0xFB), Color.FromArgb(0xFF, 0xF2, 0xF5), 90f);
            using Pen border = new(Color.FromArgb(0xF0, 0xD2, 0xDA), 1.4f);
            g.FillPath(bg, cardPath);
            g.DrawPath(border, cardPath);
        }

        RectangleF inner = RectangleF.Inflate(card, -14f, -14f);
        using (GraphicsPath innerPath = CreateRoundedRect(inner, 10f))
        using (Pen framePen = new(Color.FromArgb(135, 0xE2, 0xA8, 0xB6), 1.2f))
            g.DrawPath(framePen, innerPath);

        // 左上角与右下角对角和纸胶带（右下角避开签名与下划线区域）
        DrawWashiTape(g, card.Left + 52f, card.Top + 18f, 108f, 24f, -32f,
            Color.FromArgb(150, 0xF5, 0xB7, 0xC6), Color.FromArgb(90, 0xFF, 0xFF, 0xFF));
        DrawWashiTape(g, card.Right - 34f, card.Bottom - 8f, 84f, 20f, -32f,
            Color.FromArgb(135, 0xF7, 0xC8, 0xD3), Color.FromArgb(85, 0xFF, 0xFF, 0xFF));

        float lineStartY = card.Top + 114f;
        const float lineStep = 44f;
        using (Pen dotPen = new(Color.FromArgb(165, 0xEB, 0xB8, 0xC6), 1.3f))
        {
            dotPen.DashStyle = DashStyle.Custom;
            dotPen.DashPattern = new[] { 3.5f, 3.5f };
            for (float y = lineStartY; y <= card.Bottom - 68f; y += lineStep)
                g.DrawLine(dotPen, card.Left + 52f, y, card.Right - 52f, y);
        }

        DrawSakuraBlossom(g, card.Right - 78f, card.Top + 68f, 30f, 12f);
        DrawSinglePetal(g, card.Right - 130f, card.Top + 92f, 11f, -35f, Color.FromArgb(185, 0xF7, 0xB4, 0xC6));
        DrawSinglePetal(g, card.Right - 48f, card.Top + 116f, 9f, 40f, Color.FromArgb(165, 0xF9, 0xC5, 0xD3));

        string title = ctx.IsAuto ? "温柔小纸条" : "小纸条";
        using Font titleFont = new(ctx.FontFamily, 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush titleBrush = new(Color.FromArgb(0x9A, 0x52, 0x66));
        float titleX = card.Left + 56f;
        float titleY = card.Top + 48f;
        g.DrawString(title, titleFont, titleBrush, titleX, titleY, ctx.TextFormat);
        float titleW = g.MeasureString(title, titleFont, int.MaxValue, ctx.TextFormat).Width;
        DrawRotatedHeart(g, titleX + titleW + 18f, titleY + 15f, 17f, 6f, Color.FromArgb(0xE8, 0x7A, 0x95));

        DrawBodyLines(ctx, card.Left + 56f, lineStartY + lineStep - 35f,
            card.Width - 112f, lineStep, 5, 29f, Color.FromArgb(0x4E, 0x3B, 0x41));

        // 签名略微左移（rightPadding = 68）以与右下角装饰胶带留出充足呼吸感
        DrawFooter(ctx, card.Left + 56f, 68f,
            Color.FromArgb(0xB9, 0x8D, 0x9A), Color.FromArgb(0xA6, 0x52, 0x6A),
            Color.FromArgb(100, 0xD9, 0x89, 0xA0));
    }

    // ================= 3. Matcha · 晨露抹茶（清新方格邮戳版） =================
    static void RenderMatcha(NoteCardContext ctx)
    {
        Graphics g = ctx.Graphics;
        RectangleF card = ctx.CardRect;

        g.Clear(Color.FromArgb(0xE9, 0xF0, 0xE6));
        DrawCardShadow(g, card, 14f, Color.FromArgb(24, 62, 86, 60));

        using (GraphicsPath cardPath = CreateRoundedRect(card, 14f))
        {
            using SolidBrush paper = new(Color.FromArgb(0xFB, 0xFD, 0xF8));
            using Pen border = new(Color.FromArgb(0xCE, 0xDC, 0xC8), 1.4f);
            g.FillPath(paper, cardPath);
            g.SetClip(cardPath);

            using Pen gridPen = new(Color.FromArgb(52, 0x8E, 0xB3, 0x86), 1f);
            for (float x = card.Left + 22f; x < card.Right; x += 22f)
                g.DrawLine(gridPen, x, card.Top, x, card.Bottom);
            for (float y = card.Top + 22f; y < card.Bottom; y += 22f)
                g.DrawLine(gridPen, card.Left, y, card.Right, y);

            using SolidBrush topBar = new(Color.FromArgb(0xD9, 0xE9, 0xD2));
            g.FillRectangle(topBar, card.Left, card.Top, card.Width, 12f);

            g.ResetClip();
            g.DrawPath(border, cardPath);
        }

        DrawPostmarkStamp(g, card.Right - 82f, card.Top + 72f, 34f, ctx.StampMonthDay,
            Color.FromArgb(145, 0x56, 0x85, 0x5E), ctx.FontFamily);

        float lineStartY = card.Top + 114f;
        const float lineStep = 44f;
        using (Pen hPen = new(Color.FromArgb(120, 0x8F, 0xB5, 0x8B), 1.3f))
        {
            for (float y = lineStartY; y <= card.Bottom - 68f; y += lineStep)
                g.DrawLine(hPen, card.Left + 48f, y, card.Right - 48f, y);
        }

        string title = ctx.IsAuto ? "温柔小纸条" : "小纸条";
        using Font titleFont = new(ctx.FontFamily, 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush titleBrush = new(Color.FromArgb(0x3D, 0x66, 0x46));
        float titleX = card.Left + 52f;
        float titleY = card.Top + 46f;
        g.DrawString(title, titleFont, titleBrush, titleX, titleY, ctx.TextFormat);
        float titleW = g.MeasureString(title, titleFont, int.MaxValue, ctx.TextFormat).Width;
        DrawLeafSprout(g, titleX + titleW + 20f, titleY + 18f, 16f, Color.FromArgb(0x6D, 0xA3, 0x6F));

        DrawBodyLines(ctx, card.Left + 52f, lineStartY + lineStep - 35f,
            card.Width - 104f, lineStep, 5, 29f, Color.FromArgb(0x33, 0x44, 0x37));

        DrawFooter(ctx, card.Left + 52f, 46f,
            Color.FromArgb(0x7F, 0x99, 0x82), Color.FromArgb(0x3D, 0x6E, 0x48),
            Color.FromArgb(110, 0x6D, 0xA3, 0x6F));
    }

    // ================= 4. Starry · 晚安星夜（深夜护眼月光版） =================
    static void RenderStarry(NoteCardContext ctx)
    {
        Graphics g = ctx.Graphics;
        RectangleF card = ctx.CardRect;

        g.Clear(Color.FromArgb(0x13, 0x18, 0x29));
        DrawCardShadow(g, card, 16f, Color.FromArgb(95, 0, 0, 0));

        using (GraphicsPath cardPath = CreateRoundedRect(card, 16f))
        {
            using LinearGradientBrush bg = new(card,
                Color.FromArgb(0x21, 0x2A, 0x46), Color.FromArgb(0x19, 0x20, 0x37), 125f);
            using Pen border = new(Color.FromArgb(115, 0xD9, 0xC0, 0x8C), 1.4f);
            g.FillPath(bg, cardPath);
            g.DrawPath(border, cardPath);
        }

        RectangleF inner = RectangleF.Inflate(card, -14f, -14f);
        using (GraphicsPath innerPath = CreateRoundedRect(inner, 10f))
        using (Pen framePen = new(Color.FromArgb(65, 0xE6, 0xCE, 0x9A), 1.1f))
            g.DrawPath(framePen, innerPath);

        // 径向柔和光晕 + 透明裁切弯月（无硬边暗圆）
        DrawCrescentMoonWithGlow(g, card.Right - 76f, card.Top + 68f, 24f, Color.FromArgb(0xF6, 0xDF, 0x9C));
        DrawSparkle(g, card.Right - 122f, card.Top + 56f, 9f, Color.FromArgb(215, 0xF5, 0xE0, 0xA3));
        DrawSparkle(g, card.Right - 108f, card.Top + 92f, 6f, Color.FromArgb(155, 0xE8, 0xD5, 0x9E));
        DrawSparkle(g, card.Left + 52f, card.Bottom - 84f, 7f, Color.FromArgb(120, 0xE8, 0xD5, 0x9E));
        DrawSparkle(g, card.Right - 46f, card.Top + 108f, 5f, Color.FromArgb(130, 0xF5, 0xE0, 0xA3));

        using (SolidBrush starDot = new(Color.FromArgb(90, 0xF5, 0xE6, 0xBC)))
        {
            float[,] dots =
            {
                { 180f, 56f, 2.2f }, { 320f, 48f, 1.8f }, { 490f, 60f, 2.0f },
                { 560f, 88f, 1.6f }, { 92f, 405f, 1.8f }, { 260f, 428f, 1.5f }
            };
            for (int i = 0; i < dots.GetLength(0); i++)
                g.FillEllipse(starDot, card.Left + dots[i, 0], card.Top + dots[i, 1], dots[i, 2] * 2f, dots[i, 2] * 2f);
        }

        float lineStartY = card.Top + 114f;
        const float lineStep = 44f;
        using (Pen hPen = new(Color.FromArgb(42, 0xD8, 0xE0, 0xF5), 1.2f))
        {
            for (float y = lineStartY; y <= card.Bottom - 68f; y += lineStep)
                g.DrawLine(hPen, card.Left + 52f, y, card.Right - 52f, y);
        }

        string title = ctx.IsAuto ? "晚安小纸条" : "小纸条";
        using Font titleFont = new(ctx.FontFamily, 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush titleBrush = new(Color.FromArgb(0xF2, 0xDA, 0x9C));
        float titleX = card.Left + 56f;
        float titleY = card.Top + 48f;
        g.DrawString(title, titleFont, titleBrush, titleX, titleY, ctx.TextFormat);
        float titleW = g.MeasureString(title, titleFont, int.MaxValue, ctx.TextFormat).Width;
        DrawSparkle(g, titleX + titleW + 18f, titleY + 14f, 10f, Color.FromArgb(0xF6, 0xDF, 0x9C));

        DrawBodyLines(ctx, card.Left + 56f, lineStartY + lineStep - 35f,
            card.Width - 112f, lineStep, 5, 29f, Color.FromArgb(0xF1, 0xEC, 0xDF));

        DrawFooter(ctx, card.Left + 56f, 46f,
            Color.FromArgb(0x98, 0xA3, 0xBE), Color.FromArgb(0xF0, 0xD5, 0x93),
            Color.FromArgb(95, 0xF0, 0xD5, 0x93));
    }

    // ================= 通用排版与矢量绘图工具 =================

    static void DrawBodyLines(NoteCardContext ctx, float x, float startY, float maxWidth,
        float lineStep, int maxLines, float fontSize, Color color)
    {
        using Font textFont = new(ctx.FontFamily, fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush textBrush = new(color);
        List<string> lines = WrapText(ctx.Graphics, ctx.Content, textFont, maxWidth, ctx.TextFormat);
        int count = Math.Min(lines.Count, maxLines);
        float y = startY;
        for (int i = 0; i < count; i++)
        {
            string line = lines[i];
            if (i == count - 1 && lines.Count > maxLines)
                line = line.Length > 2 ? line[..^2] + "……" : line + "……";
            ctx.Graphics.DrawString(line, textFont, textBrush, x, y, ctx.TextFormat);
            y += lineStep;
        }
    }

    static void DrawFooter(NoteCardContext ctx, float leftX, float rightPadding,
        Color dateColor, Color signColor, Color underlineColor)
    {
        Graphics g = ctx.Graphics;
        RectangleF card = ctx.CardRect;

        using Font dateFont = new(ctx.FontFamily, 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush dateBrush = new(dateColor);
        g.DrawString(ctx.DateDisplay, dateFont, dateBrush, leftX, card.Bottom - 44f, ctx.TextFormat);

        using Font signFont = new(ctx.FontFamily, 22f, FontStyle.Regular, GraphicsUnit.Pixel);
        using SolidBrush signBrush = new(signColor);
        string signText = $"—— {ctx.Signature}";
        SizeF signSize = g.MeasureString(signText, signFont, int.MaxValue, ctx.TextFormat);
        float signX = Math.Max(leftX + 180f, card.Right - rightPadding - signSize.Width);
        float signY = card.Bottom - 48f;
        g.DrawString(signText, signFont, signBrush, signX, signY, ctx.TextFormat);

        using Pen underPen = new(underlineColor, 1.4f);
        underPen.StartCap = LineCap.Round;
        underPen.EndCap = LineCap.Round;
        float uy = signY + signSize.Height + 2f;
        g.DrawBezier(underPen,
            signX + 18f, uy,
            signX + signSize.Width * 0.45f, uy - 2.2f,
            signX + signSize.Width * 0.78f, uy + 1.8f,
            signX + signSize.Width + 2f, uy - 1.2f);
    }

    static void DrawCardShadow(Graphics g, RectangleF card, float radius, Color baseColor)
    {
        for (int i = 5; i >= 1; i--)
        {
            RectangleF r = new(card.X + i * 0.9f, card.Y + i * 1.6f, card.Width, card.Height);
            int alpha = Math.Max(4, baseColor.A / (i + 1));
            using GraphicsPath p = CreateRoundedRect(r, radius + i * 0.5f);
            using SolidBrush b = new(Color.FromArgb(alpha, baseColor));
            g.FillPath(b, p);
        }
    }

    static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2f;
        GraphicsPath path = new();
        path.AddArc(r.X, r.Y, d, d, 180f, 90f);
        path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
        path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    static void DrawBinderHole(Graphics g, float cx, float cy, float r, Color fillColor)
    {
        using SolidBrush shadow = new(Color.FromArgb(55, 110, 95, 78));
        using SolidBrush fill = new(fillColor);
        using Pen rim = new(Color.FromArgb(0xD4, 0xCA, 0xBC), 1.2f);
        g.FillEllipse(shadow, cx - r - 0.8f, cy - r - 0.8f, r * 2f + 1.2f, r * 2f + 1.2f);
        g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
        g.DrawEllipse(rim, cx - r, cy - r, r * 2f, r * 2f);
    }

    static void DrawWashiTape(Graphics g, float cx, float cy, float width, float height,
        float angle, Color fillColor, Color stripeColor)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angle);

        List<PointF> pts = new();
        float hw = width / 2f;
        float hh = height / 2f;
        pts.Add(new PointF(-hw, -hh));
        pts.Add(new PointF(hw, -hh));
        const int teeth = 5;
        for (int i = 1; i < teeth; i++)
        {
            float y = -hh + height * i / teeth;
            pts.Add(new PointF(hw - (i % 2 == 1 ? 3.5f : 0f), y));
        }
        pts.Add(new PointF(hw, hh));
        pts.Add(new PointF(-hw, hh));
        for (int i = teeth - 1; i >= 1; i--)
        {
            float y = -hh + height * i / teeth;
            pts.Add(new PointF(-hw + (i % 2 == 1 ? 3.5f : 0f), y));
        }

        using GraphicsPath p = new();
        p.AddPolygon(pts.ToArray());
        using SolidBrush b = new(fillColor);
        g.FillPath(b, p);

        g.SetClip(p);
        using Pen stripe = new(stripeColor, 2.2f);
        for (float x = -hw - height; x < hw + height; x += 12f)
            g.DrawLine(stripe, x, hh + 2f, x + height, -hh - 2f);
        g.Restore(state);
    }

    static void DrawRotatedHeart(Graphics g, float cx, float cy, float size, float angle, Color color)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angle);
        using GraphicsPath heart = CreateHeartPath(0f, 0f, size);
        using SolidBrush brush = new(color);
        g.FillPath(brush, heart);
        g.Restore(state);
    }

    static GraphicsPath CreateHeartPath(float cx, float cy, float size)
    {
        float topDipY = cy - size * 0.16f;
        float bottomY = cy + size * 0.44f;
        float topPeakY = cy - size * 0.46f;
        float sideX = size * 0.68f;
        float upperCtrlX = size * 0.34f;
        float lowerCtrlY = cy + size * 0.14f;

        GraphicsPath path = new();
        path.AddBezier(cx, bottomY, cx - sideX * 0.95f, lowerCtrlY, cx - sideX, topPeakY, cx - upperCtrlX, topPeakY);
        path.AddBezier(cx - upperCtrlX, topPeakY, cx - size * 0.10f, topPeakY, cx, topDipY - size * 0.06f, cx, topDipY);
        path.AddBezier(cx, topDipY, cx, topDipY - size * 0.06f, cx + size * 0.10f, topPeakY, cx + upperCtrlX, topPeakY);
        path.AddBezier(cx + upperCtrlX, topPeakY, cx + sideX, topPeakY, cx + sideX * 0.95f, lowerCtrlY, cx, bottomY);
        path.CloseFigure();
        return path;
    }

    static void DrawSakuraBlossom(Graphics g, float cx, float cy, float radius, float startAngle)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = startAngle + i * 72f;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(a);
            using GraphicsPath petal = new();
            petal.AddBezier(0f, -3f, -radius * 0.48f, -radius * 0.42f, -radius * 0.34f, -radius * 0.96f, -radius * 0.06f, -radius);
            petal.AddLine(-radius * 0.06f, -radius, 0f, -radius * 0.84f);
            petal.AddLine(0f, -radius * 0.84f, radius * 0.06f, -radius);
            petal.AddBezier(radius * 0.06f, -radius, radius * 0.34f, -radius * 0.96f, radius * 0.48f, -radius * 0.42f, 0f, -3f);
            petal.CloseFigure();
            using LinearGradientBrush pb = new(new PointF(0f, -radius), new PointF(0f, 0f),
                Color.FromArgb(225, 0xFB, 0xCE, 0xDA), Color.FromArgb(235, 0xF2, 0x8F, 0xA8));
            g.FillPath(pb, petal);
            g.Restore(st);
        }
        using SolidBrush center = new(Color.FromArgb(0xF7, 0xD9, 0x7A));
        g.FillEllipse(center, cx - 4.5f, cy - 4.5f, 9f, 9f);
    }

    static void DrawSinglePetal(Graphics g, float cx, float cy, float size, float angle, Color color)
    {
        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angle);
        using GraphicsPath p = new();
        p.AddBezier(0f, size, -size * 0.65f, 0f, -size * 0.45f, -size, 0f, -size * 0.8f);
        p.AddBezier(0f, -size * 0.8f, size * 0.45f, -size, size * 0.65f, 0f, 0f, size);
        p.CloseFigure();
        using SolidBrush b = new(color);
        g.FillPath(b, p);
        g.Restore(st);
    }

    static void DrawPostmarkStamp(Graphics g, float cx, float cy, float r, string label, Color color, FontFamily font)
    {
        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(-11f);

        using Pen outer = new(color, 1.8f);
        using Pen inner = new(Color.FromArgb(color.A * 2 / 3, color), 1.0f);
        g.DrawEllipse(outer, -r, -r, r * 2f, r * 2f);
        g.DrawEllipse(inner, -(r - 5f), -(r - 5f), (r - 5f) * 2f, (r - 5f) * 2f);
        g.DrawLine(inner, -r + 6f, -10f, r - 6f, -10f);
        g.DrawLine(inner, -r + 6f, 10f, r - 6f, 10f);

        using Font f = new(font, 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        using SolidBrush b = new(color);
        using StringFormat sf = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(label, f, b, new RectangleF(-r, -10f, r * 2f, 20f), sf);

        using Font sub = new(font, 10f, FontStyle.Regular, GraphicsUnit.Pixel);
        g.DrawString("NOTES", sub, b, new RectangleF(-r, -r + 4f, r * 2f, 14f), sf);
        g.DrawString("★ ★", sub, b, new RectangleF(-r, 11f, r * 2f, 14f), sf);
        g.Restore(st);
    }

    static void DrawLeafSprout(Graphics g, float cx, float cy, float size, Color color)
    {
        using SolidBrush b = new(color);
        using Pen stem = new(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(stem, cx, cy + size * 0.45f, cx, cy, cx + 2f, cy - size * 0.3f, cx + 1f, cy - size * 0.45f);

        using GraphicsPath left = new();
        left.AddBezier(cx, cy, cx - size * 0.75f, cy - size * 0.1f, cx - size * 0.75f, cy - size * 0.75f, cx - size * 0.05f, cy - size * 0.55f);
        left.AddBezier(cx - size * 0.05f, cy - size * 0.55f, cx - size * 0.15f, cy - size * 0.2f, cx, cy - 2f, cx, cy);
        left.CloseFigure();
        g.FillPath(b, left);

        using GraphicsPath right = new();
        right.AddBezier(cx + 1f, cy - size * 0.12f, cx + size * 0.8f, cy - size * 0.18f, cx + size * 0.82f, cy - size * 0.82f, cx + size * 0.12f, cy - size * 0.62f);
        right.AddBezier(cx + size * 0.12f, cy - size * 0.62f, cx + size * 0.18f, cy - size * 0.28f, cx + 1f, cy - size * 0.14f, cx + 1f, cy - size * 0.12f);
        right.CloseFigure();
        g.FillPath(b, right);
    }

    static void DrawCrescentMoonWithGlow(Graphics g, float cx, float cy, float r, Color moonColor)
    {
        // 使用 PathGradientBrush 绘制自然羽化光晕，边缘平滑融入夜空
        float glowR = r * 1.95f;
        using (GraphicsPath glowPath = new())
        {
            glowPath.AddEllipse(cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);
            using PathGradientBrush glowBrush = new(glowPath)
            {
                CenterPoint = new PointF(cx - r * 0.15f, cy),
                CenterColor = Color.FromArgb(62, moonColor),
                SurroundColors = new[] { Color.FromArgb(0, moonColor) }
            };
            g.FillPath(glowBrush, glowPath);
        }

        // 用 Region.Exclude 裁出真正透明弯月，避免遮盖背后光晕
        using GraphicsPath moonPath = new();
        moonPath.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
        using GraphicsPath cutPath = new();
        cutPath.AddEllipse(cx - r * 0.42f, cy - r * 1.10f, r * 1.85f, r * 1.85f);

        GraphicsState state = g.Save();
        using Region moonRegion = new(moonPath);
        moonRegion.Exclude(cutPath);
        g.SetClip(moonRegion, CombineMode.Intersect);
        using SolidBrush moonBrush = new(moonColor);
        g.FillPath(moonBrush, moonPath);
        g.Restore(state);
    }

    static void DrawSparkle(Graphics g, float cx, float cy, float r, Color color)
    {
        float inner = r * 0.24f;
        PointF[] pts =
        {
            new PointF(cx, cy - r), new PointF(cx + inner, cy - inner),
            new PointF(cx + r, cy), new PointF(cx + inner, cy + inner),
            new PointF(cx, cy + r), new PointF(cx - inner, cy + inner),
            new PointF(cx - r, cy), new PointF(cx - inner, cy - inner)
        };
        using SolidBrush b = new(color);
        g.FillPolygon(b, pts);
    }

    static List<string> WrapText(Graphics g, string text, Font font, float maxWidth, StringFormat format)
    {
        List<string> result = new();
        string normalized = (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
        string[] paragraphs = normalized.Split('\n');

        foreach (string rawPara in paragraphs)
        {
            string para = rawPara.Trim();
            if (para.Length == 0)
                continue;

            string current = "";
            foreach (char c in para)
            {
                string candidate = current + c;
                float measured = g.MeasureString(candidate, font, int.MaxValue, format).Width;
                if (measured > maxWidth && current.Length > 0)
                {
                    result.Add(current);
                    current = c.ToString();
                }
                else
                {
                    current = candidate;
                }
            }

            if (current.Length > 0)
                result.Add(current);
        }

        if (result.Count == 0 && string.IsNullOrWhiteSpace(text) == false)
            result.Add(text.Trim());

        return result;
    }

    static FontFamily CreateFontFamily()
    {
        string[] candidates = { "KaiTi", "楷体", "STKaiti", "FangSong", "SimSun", "Microsoft YaHei" };
        foreach (string name in candidates)
        {
            try
            {
                FontFamily family = new(name);
                if (family.IsStyleAvailable(FontStyle.Regular))
                    return family;
                family.Dispose();
            }
            catch
            {
                // 系统未安装该字体时尝试下一个候选
            }
        }
        return new FontFamily(GenericFontFamilies.SansSerif);
    }
}
