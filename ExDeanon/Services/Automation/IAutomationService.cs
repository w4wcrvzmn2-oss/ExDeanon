using System;
using System.Threading.Tasks;
using ExDeanon.Models;

namespace ExDeanon.Services.Automation;

public interface IAutomationService
{
    /// <summary>Запустить фоновый планировщик (тики по таймеру).</summary>
    void Start();

    /// <summary>Остановить планировщик.</summary>
    void Stop();

    /// <summary>Выполнить задачу немедленно (скачать прайсы + записать цены в «наши» DBF).</summary>
    Task RunTaskNowAsync(AutomationTask task);

    /// <summary>Выполнить все включённые задачи немедленно (из трея).</summary>
    Task RunAllEnabledNowAsync();

    /// <summary>Сообщения о ходе работы — пишутся в журнал главного окна.</summary>
    event Action<string>? Log;
}
