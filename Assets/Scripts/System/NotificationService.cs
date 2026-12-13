using System;
using System.Collections;
using UnityEngine;
#if UNITY_IOS
using Unity.Notifications.iOS;
#endif
#if UNITY_ANDROID
using Unity.Notifications.Android;
#endif

[Serializable]
public class NotificationPreferences
{
    public bool enabled;
    public int hour = 20;
    public int minute;
}

public class NotificationService : MonoBehaviour
{
    private const string NotificationId = "habit_library_daily_todo";
    private const string AndroidChannelId = "daily_todo_reminder";

    public static NotificationService Instance { get; private set; }
    public NotificationPreferences Preferences { get; private set; }
    public string LastStatus { get; private set; } = string.Empty;
    public event Action PreferencesChanged;

    private JSONManager jsonManager;
    private bool initialized;

    public void Initialize(JSONManager manager)
    {
        if (initialized)
        {
            return;
        }

        initialized = true;
        Instance = this;
        jsonManager = manager ?? new JSONManager();
        Preferences = jsonManager.LoadData<NotificationPreferences>(Constants.NotificationPreferencesData) ??
                      new NotificationPreferences();
        NormalizePreferences();
        ApplySchedule(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool SetPreferences(bool enabled, int hour, int minute)
    {
        if (!initialized)
        {
            Initialize(GameManager.Instance == null ? null : GameManager.Instance.jsonManager);
        }

        string checkpoint = JsonUtility.ToJson(Preferences);
        Preferences.enabled = enabled;
        Preferences.hour = Mathf.Clamp(hour, 0, 23);
        Preferences.minute = Mathf.Clamp(minute, 0, 59);
        if (!jsonManager.SaveData(Constants.NotificationPreferencesData, Preferences))
        {
            JsonUtility.FromJsonOverwrite(checkpoint, Preferences);
            LastStatus = "알림 설정을 저장하지 못했습니다. 다시 시도해 주세요.";
            PreferencesChanged?.Invoke();
            return false;
        }
        LastStatus = enabled ? "하루 한 번 알림을 설정했습니다." : "알림을 껐습니다.";
        ApplySchedule(enabled);
        PreferencesChanged?.Invoke();
        return true;
    }

    private void NormalizePreferences()
    {
        Preferences.hour = Mathf.Clamp(Preferences.hour, 0, 23);
        Preferences.minute = Mathf.Clamp(Preferences.minute, 0, 59);
    }

    private void ApplySchedule(bool requestPermission)
    {
#if UNITY_IOS
        iOSNotificationCenter.RemoveScheduledNotification(NotificationId);
        if (!Preferences.enabled)
        {
            return;
        }

        if (requestPermission)
        {
            StartCoroutine(RequestIosAuthorizationAndSchedule());
        }
        else
        {
            ScheduleIosNotification();
        }
#elif UNITY_ANDROID
        AndroidNotificationCenter.CancelAllScheduledNotifications();
        if (!Preferences.enabled)
        {
            return;
        }

        AndroidNotificationCenter.RegisterNotificationChannel(new AndroidNotificationChannel
        {
            Id = AndroidChannelId,
            Name = "하루 한 번 투두 알림",
            Importance = Importance.Default,
            Description = "설정한 시간에 오늘의 할 일을 알려 줍니다."
        });
        DateTime fireTime = GetNextNotificationTime();
        AndroidNotification notification = new AndroidNotification
        {
            Title = "Habit Library",
            Text = "오늘의 약속을 한 줄 기록해 볼까요?",
            FireTime = fireTime,
            RepeatInterval = TimeSpan.FromDays(1)
        };
        AndroidNotificationCenter.SendNotification(notification, AndroidChannelId);
#endif
    }

#if UNITY_IOS
    private IEnumerator RequestIosAuthorizationAndSchedule()
    {
        using (AuthorizationRequest request = new AuthorizationRequest(
                   AuthorizationOption.Alert | AuthorizationOption.Sound | AuthorizationOption.Badge,
                   false))
        {
            while (!request.IsFinished)
            {
                yield return null;
            }

            if (!request.Granted)
            {
                Preferences.enabled = false;
                jsonManager.SaveData(Constants.NotificationPreferencesData, Preferences);
                LastStatus = "알림 권한이 꺼져 있습니다. 아이폰 설정에서 알림을 허용할 수 있어요.";
                PreferencesChanged?.Invoke();
                yield break;
            }
        }
        // The user may have turned reminders off while the system dialog was open.
        if (Preferences.enabled) ScheduleIosNotification();
    }

    private void ScheduleIosNotification()
    {
        iOSNotification notification = new iOSNotification
        {
            Identifier = NotificationId,
            Title = "Habit Library",
            Body = "오늘의 약속을 한 줄 기록해 볼까요?",
            ShowInForeground = true,
            ForegroundPresentationOption = PresentationOption.Alert | PresentationOption.Sound,
            Trigger = new iOSNotificationCalendarTrigger
            {
                Hour = Preferences.hour,
                Minute = Preferences.minute,
                Repeats = true
            }
        };
        iOSNotificationCenter.ScheduleNotification(notification);
    }
#endif

    private DateTime GetNextNotificationTime()
    {
        DateTime now = DateTime.Now;
        DateTime next = now.Date.AddHours(Preferences.hour).AddMinutes(Preferences.minute);
        return next <= now ? next.AddDays(1) : next;
    }
}
