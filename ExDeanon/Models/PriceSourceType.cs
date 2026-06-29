namespace ExDeanon.Models;

public enum PriceSourceType
{
    /// <summary>Наш прайс (Фагот).</summary>
    Fagot = 0,

    /// <summary>Прайс с FTP-профиля (когда загрузка с FTP будет подключена).</summary>
    FtpSupplier = 1,

    /// <summary>Внешние прайсы: любые DBF, не распознанные как Фагот или FTP.</summary>
    Competitor = 2,
}
