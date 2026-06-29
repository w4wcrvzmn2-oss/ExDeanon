using System;
using System.Text;
using ExDeanon.Models;

namespace ExDeanon.Services.Ftp;

public static class FtpEncodingHelper
{
    public static Encoding GetEncoding(FtpDbfEncodingOption option) =>
        option switch
        {
            FtpDbfEncodingOption.Windows1251 => Encoding.GetEncoding(1251),
            FtpDbfEncodingOption.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            _ => Encoding.GetEncoding(866),
        };

    public static string GetDisplayName(FtpDbfEncodingOption option) =>
        option switch
        {
            FtpDbfEncodingOption.Windows1251 => "Windows-1251",
            FtpDbfEncodingOption.Utf8 => "UTF-8",
            _ => "DOS-866",
        };
}
