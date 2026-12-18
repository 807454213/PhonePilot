using System;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class AgentQuestion
{
    internal const string Continue = "已完成，继续";
    internal readonly string Text;
    internal readonly string[] Choices;
    internal readonly bool Manual;
    internal AgentQuestion(string text, string[] choices = null, bool manual = false)
    {
        if (!manual && Regex.IsMatch(text + "\n" + String.Join(" ", choices ?? new string[0]),
            @"密码|验证码|口令|密钥|动态码|API\s*Key|\b(password|passcode|otp|verification code)\b", RegexOptions.IgnoreCase))
        {
            text = "这一步涉及登录凭证，请直接在手机上完成。完成后选择“已完成，继续”。";
            manual = true;
        }
        if (manual) choices = new[] { Continue, "取消任务" };
        Text = text; Choices = choices ?? new string[0]; Manual = manual;
    }
    internal static bool LooksLikeQuestion(string text)
    {
        string visible = Regex.Replace(text, "“[^”]*”|「[^」]*」|\"[^\"]*\"|'[^']*'", "");
        return Regex.IsMatch(visible, @"[?？]|不确定|不清楚|看不清|无法|不能确认|未能|未找到|没有找到|不支持|请(?:选择|确认|告诉|提供|先)|需要.{0,5}(?:你|您|确认|手动|补充)|哪个|哪一");
    }
    internal static bool IsCancel(string answer)
    { return new[] { "取消", "取消任务", "停止", "停止任务", "结束任务" }.Contains(answer.Trim()); }
}
