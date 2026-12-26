namespace Duet.Shared.Contracts;

/// <summary>Базовые пути API и хаба, общие для сервера, мобильного приложения и админки.</summary>
public static class ApiRoutes
{
    public const string V1 = "/api/v1";
    public const string Hub = "/hubs/duet";

    public static class Auth
    {
        public const string Setup = $"{V1}/auth/setup";
        public const string Login = $"{V1}/auth/login";
        public const string Refresh = $"{V1}/auth/refresh";
        public const string Logout = $"{V1}/auth/logout";
        public const string Me = $"{V1}/auth/me";
        public const string ChangePassword = $"{V1}/auth/change-password";
        public const string FcmToken = $"{V1}/auth/fcm-token";
    }

    public static class Pairing
    {
        public const string Invites = $"{V1}/invites";
        public const string Preview = $"{V1}/pairing/preview";
        public const string Accept = $"{V1}/pairing/accept";
    }

    public static class Tasks
    {
        public const string Root = $"{V1}/tasks";
        public const string ById = $"{Root}/{{id:guid}}";
        public const string Complete = $"{ById}/complete";
        public const string Reopen = $"{ById}/reopen";
        public const string Reminders = $"{ById}/reminders";
    }

    public static class Events
    {
        public const string Root = $"{V1}/events";
        public const string ById = $"{Root}/{{id:guid}}";
    }

    public static class Chat
    {
        public const string Messages = $"{V1}/messages";
        public const string ById = $"{Messages}/{{id:guid}}";
        public const string Reactions = $"{ById}/reactions";
        public const string Pin = $"{ById}/pin";
        public const string Search = $"{Messages}/search";
        public const string Read = $"{V1}/chat/read";
    }

    public static class Media
    {
        public const string Uploads = $"{V1}/media/uploads";
        public const string UploadById = $"{Uploads}/{{id:guid}}";
        public const string UploadPart = $"{UploadById}/parts/{{part:int}}";
        public const string Complete = $"{UploadById}/complete";
        public const string ById = $"{V1}/media/{{id:guid}}";
        public const string Content = $"{ById}/content";
        public const string Thumbnail = $"{ById}/thumbnail";
        public const string Quota = $"{V1}/media/quota";
    }

    public static class Cycle
    {
        public const string Profile = $"{V1}/cycle/profile";
        public const string Entries = $"{V1}/cycle/entries";
        public const string EntryById = $"{Entries}/{{id:guid}}";
        public const string Share = $"{V1}/cycle/share";
    }

    public static class Lists
    {
        public const string Root = $"{V1}/lists";
        public const string ById = $"{Root}/{{id:guid}}";
        public const string Items = $"{Root}/{{id:guid}}/items";
        public const string ItemById = $"{Items}/{{itemId:guid}}";
    }

    public static class Anniversaries
    {
        public const string Countdown = $"{V1}/anniversaries/countdown";
    }

    public static class Hugs
    {
        public const string Root = $"{V1}/hugs";
        public const string Stats = $"{Root}/stats";
    }

    public static class Streaks
    {
        public const string Root = $"{V1}/streaks";
    }

    public static class Digest
    {
        public const string Current = $"{V1}/digest/current";
        public const string History = $"{V1}/digest/history";
    }

    public static class Capsules
    {
        public const string Root = $"{V1}/capsules";
        public const string ById = $"{Root}/{{id:guid}}";
        public const string Content = $"{ById}/content";
        public const string PurgeHot = $"{ById}/purge-hot";
    }

    public static class Budget
    {
        public const string Root = $"{V1}/expenses";
        public const string ById = $"{Root}/{{id:guid}}";
        public const string Summary = $"{Root}/summary";
    }

    public static class Sync
    {
        public const string Delta = $"{V1}/sync";
    }

    public static class Admin
    {
        public const string Dashboard = $"{V1}/admin/dashboard";
        public const string Users = $"{V1}/admin/users";
        public const string Sessions = $"{V1}/admin/sessions";
        public const string SessionById = $"{Sessions}/{{id:guid}}";
        public const string Quotas = $"{V1}/admin/quotas";
        public const string Storage = $"{V1}/admin/storage";
        public const string BackupNow = $"{V1}/admin/backups/now";
        public const string BackupSchedule = $"{V1}/admin/backups/schedule";
        public const string Logs = $"{V1}/admin/logs";
        public const string BroadcastPush = $"{V1}/admin/broadcast-push";
        public const string ResetPassword = $"{V1}/admin/users/{{id:guid}}/reset-password";
    }
}
