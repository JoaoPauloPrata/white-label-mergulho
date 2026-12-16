using System.Globalization;
using AzuliaWhiteLabel.Application.Common.Behaviors;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.Assemblies = [typeof(DependencyInjection)];
            // Order matters: an invalid request never opens a transaction.
            options.PipelineBehaviors = [typeof(ValidationBehavior<,>), typeof(UnitOfWorkBehavior<,>)];
        });

        // Fallback validation messages (when the catalog has no entry for the code) in PT-BR.
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("pt-BR");
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddScoped<Invitations.Commands.InvitationGuard>();
        services.AddScoped<Students.EnrollmentService>();
        services.AddScoped<Evaluations.EvaluationAccess>();
        services.AddScoped<Evaluations.LevelPromotion>();
        services.AddScoped<Notifications.INotifier, Notifications.Notifier>();
        services.AddScoped<Documents.DocumentService>();
        services.AddScoped<Common.Interfaces.IScheduledJob, Notifications.NotificationAlertsJob>();
        services.AddScoped<Common.Interfaces.IScheduledJob, Academics.CloseExpiredEvaluationPeriodsJob>();
        services.AddScoped<Common.Interfaces.IScheduledJob, Students.PurgeInactiveStudentsJob>();
        services.AddScoped<Integrations.ReconciliationService>();
        services.AddSingleton<Integrations.IIntegrationRuns, Integrations.IntegrationRuns>();
        services.AddScoped<Common.Interfaces.IScheduledJob, Integrations.ReconciliationJob>();

        return services;
    }
}
