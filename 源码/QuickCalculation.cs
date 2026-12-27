using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal interface IFastPhone
{
    Task<string> CurrentPackage(CancellationToken token);
    Task<UiTree> ReadUi(CancellationToken token);
    Task OpenCalculator(CancellationToken token);
    Task Tap(UiElement element, CancellationToken token);
}
internal sealed class QuickCalculation
{
    internal string Expression, Result;
    internal static bool TryParse(string instruction, out QuickCalculation calculation)
    {
        calculation = null;
        if (String.IsNullOrWhiteSpace(instruction) || instruction.Length > 6000) return false;
        string normalized = instruction.Replace("×", "*").Replace("÷", "/").Replace("乘以", "*").Replace("除以", "/");
        // Each whitespace run has a single owner, even when optional words are
        // omitted. The live preview runs synchronously while a user pastes text.
        var match = Regex.Match(normalized.Trim(), @"\A(?:请)?(?:帮我)?(?:打开|使用|用)?(?:手机|小米)?计算器[，,\s]*(?:(?:计算|算一下|算算|算)\s*)?([+-]?\d{1,8}(?:\.\d{1,6})?\s*[+*/-]\s*[+-]?\d{1,8}(?:\.\d{1,6})?)\s*(?:等于多少|是多少|的结果)?[?？。!！]?\z");
        if (!match.Success) return false;
        string expression = Regex.Replace(match.Groups[1].Value, @"\s", "");
        var values = Regex.Match(expression, @"^([+-]?\d+(?:\.\d+)?)([+*/-])([+-]?\d+(?:\.\d+)?)$");
        if (!values.Success || expression.Length > 30) return false;
        decimal a, b, result;
        if (!Decimal.TryParse(values.Groups[1].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out a) ||
            !Decimal.TryParse(values.Groups[3].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out b)) return false;
        try
        {
            switch (values.Groups[2].Value) { case "+": result = a + b; break; case "-": result = a - b; break; case "*": result = a * b; break; default: if (b == 0) return false; result = a / b; break; }
        }
        catch (OverflowException) { return false; }
        // Signed operands need app-specific unary input; let the model handle those cases.
        if (values.Groups[1].Value.Any(c => c == '+' || c == '-') || values.Groups[3].Value.Any(c => c == '+' || c == '-')) return false;
        calculation = new QuickCalculation { Expression = expression, Result = result.ToString("G29", CultureInfo.InvariantCulture) }; return true;
    }
    internal static UiElement Find(UiTree tree, string key)
    {
        var nodes = tree.Elements.Where(e => e.Package == "com.miui.calculator" && e.Clickable).ToList();
        string suffix = Char.IsDigit(key[0]) ? "digit_" + key : key == "+" ? "op_add" : key == "-" ? "op_sub" : key == "*" ? "op_mul" : key == "/" ? "op_div" : key == "." ? "dec_point" : "";
        if (suffix.Length != 0) return nodes.SingleOrDefault(e => e.ResourceId.EndsWith("/" + suffix));
        string label = key == "clear" ? "清除" : "等于";
        return nodes.SingleOrDefault(e => e.Description == label);
    }
    internal string Display
    {
        get
        {
            return Expression.Replace("*", " × ").Replace("/", " ÷ ").Replace("+", " + ").Replace("-", " − ")
                + " = " + Result;
        }
    }

    internal static bool Verified(UiTree tree, string expected)
    {
        decimal target; if (!Decimal.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out target)) return false;
        foreach (var node in tree.Elements.Where(e => e.Package == "com.miui.calculator" &&
            ((e.ResourceId.EndsWith("/expression") && e.Clickable) || e.ResourceId.EndsWith("/result"))))
        {
            foreach (string raw in new[] { node.Text, node.Description })
            {
                decimal actual; string value = raw.Replace(",", "").Replace("，", "").Replace("=", "").Replace("−", "-").Trim();
                if (Decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out actual) && Math.Abs(actual - target) <= Math.Max(0.000000001m, Math.Abs(target) * 0.000000001m)) return true;
            }
        }
        return false;
    }
    internal async Task<string> Run(IFastPhone phone, Action<string, string> report, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        token.ThrowIfCancellationRequested();
        if (await phone.CurrentPackage(token).ConfigureAwait(false) != "com.miui.calculator") await phone.OpenCalculator(token).ConfigureAwait(false);
        var tree = await phone.ReadUi(token).ConfigureAwait(false);
        if (tree.ContainsPassword) throw new ScreenUnavailableException();
        var keys = new List<string> { "clear" }; keys.AddRange(Expression.Select(c => c.ToString())); keys.Add("equal");
        var buttons = keys.Select(k => Find(tree, k)).ToList();
        if (buttons.Any(b => b == null)) return null;
        report("记录", "本地快捷流程 · 读取计算器控件，连续输入 " + Expression + "，不调用模型。");
        foreach (var button in buttons) { token.ThrowIfCancellationRequested(); await phone.Tap(button, token).ConfigureAwait(false); }
        var resultTree = await phone.ReadUi(token).ConfigureAwait(false);
        if (!Verified(resultTree, Result)) throw new Exception("计算器按键已执行，但未能核对结果。请查看手机画面，本次未声称完成。");
        string outcome = "已在手机计算器完成：" + Expression.Replace("*", " × ").Replace("/", " ÷ ") + " = " + Result + "。";
        report("助手", outcome); report("记录", "本地流程用时 " + timer.Elapsed.TotalSeconds.ToString("F1") + " 秒，模型请求 0 次。");
        return outcome;
    }
}
