using System;
using UnityEngine;

internal static class TutorialTrackingStore
{
    [Serializable]
    internal sealed class Tap
    {
        public string stage, clip, blendClip;
        public int frame, blendFrame;
        public float blendWeight;
        public long elapsedMs, utcMs;
    }

    [Serializable]
    internal sealed class Attempt
    {
        public string id, route;
        public Tap intro, win;
    }

    // JSON stores data for this UID only. One entry of each kind bounds disk use.
    private static string Key(string uid, string slot) => "tutorial.v1." + uid + "." + slot;
    internal static Attempt Read(string uid, string slot)
    {
        string value = PlayerPrefs.GetString(Key(uid, slot), "");
        if (value.Length == 0) return null;
        var attempt = JsonUtility.FromJson<Attempt>(value);
        // Unity can deserialize a null inline class as an empty object.
        if (attempt?.intro != null && string.IsNullOrEmpty(attempt.intro.stage)) attempt.intro = null;
        if (attempt?.win != null && string.IsNullOrEmpty(attempt.win.stage)) attempt.win = null;
        return attempt;
    }

    internal static void Put(string uid, string slot, Attempt attempt)
    {
        if (attempt == null) PlayerPrefs.DeleteKey(Key(uid, slot));
        else PlayerPrefs.SetString(Key(uid, slot), JsonUtility.ToJson(attempt));
    }

    internal static bool Acknowledged(string uid) => PlayerPrefs.HasKey(Key(uid, "ack"));
    internal static void Acknowledge(string uid)
    {
        if (Acknowledged(uid) && !PlayerPrefs.HasKey(Key(uid, "pending")) &&
            !PlayerPrefs.HasKey(Key(uid, "open"))) return;
        PlayerPrefs.SetInt(Key(uid, "ack"), 1);
        Put(uid, "pending", null);
        Put(uid, "open", null);
        PlayerPrefs.Save();
    }

    internal static void RecoverInterrupted(string uid)
    {
        var abandoned = Read(uid, "open");
        if (abandoned == null) return;
        Put(uid, "interrupted", abandoned);
        Put(uid, "open", null);
        PlayerPrefs.Save();
    }
}
