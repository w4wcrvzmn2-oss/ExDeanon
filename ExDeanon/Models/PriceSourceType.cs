namespace ExDeanon.Models;

public enum PriceSourceType
{
    /// <summary>Наш прайс (наш прайс).</summary>
    Own = 0,

    /// <summary>Прайс с FTP-профиля (когда загрузка с FTP будет подключена).</summary>
    FtpSupplier = 1,

    /// <summary>Внешние прайсы: любые DBF, не распознанные как наш прайс или FTP.</summary>
    Competitor = 2,
}
