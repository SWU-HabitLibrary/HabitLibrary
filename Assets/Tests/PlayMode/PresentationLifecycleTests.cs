using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class PresentationLifecycleTests
    {
        [UnityTest]
        public IEnumerator FadeOut_SupersedesAnInProgressFadeInAndKeepsInputBlocked()
        {
            GameObject overlay = new GameObject("Fade lifecycle", typeof(RectTransform), typeof(Image));
            try
            {
                Component fade = overlay.AddComponent(RuntimeType("FadeManager"));
                Set(fade, "fadeDuration", 0f);
                yield return (IEnumerator)Call(fade, "FadeOut");
                yield return null;
                Assert.That(overlay.GetComponent<Image>().color.a, Is.EqualTo(1f));
                Assert.That(overlay.GetComponent<Image>().raycastTarget, Is.True);
                yield return (IEnumerator)Call(fade, "FadeIn");
                Assert.That(overlay.GetComponent<Image>().color.a, Is.Zero);
                Assert.That(overlay.GetComponent<Image>().raycastTarget, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(overlay); }
        }

        [UnityTest]
        public IEnumerator PanelFade_CompletesWhileGameplayTimeIsPaused()
        {
            float previousScale = Time.timeScale;
            GameObject overlay = new GameObject("Panel fade lifecycle", typeof(RectTransform), typeof(Image));
            GameObject panel = new GameObject("Paused panel", typeof(RectTransform), typeof(Image));
            try
            {
                Component fade = overlay.AddComponent(RuntimeType("FadeManager"));
                Set(fade, "fadeDuration", 0.02f);
                panel.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);
                Time.timeScale = 0f;
                Call(fade, "FadeInPanel", panel);
                float deadline = Time.realtimeSinceStartup + 1f;
                while (panel.GetComponent<Image>().color.a < 1f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(panel.GetComponent<Image>().color.a, Is.EqualTo(1f));
                Call(fade, "FadeInPanel", new object[] { null });
            }
            finally
            {
                Time.timeScale = previousScale;
                UnityEngine.Object.DestroyImmediate(panel);
                UnityEngine.Object.DestroyImmediate(overlay);
            }
        }

        [UnityTest]
        public IEnumerator CustomDialogueSetBeforeStart_IsPreservedAndEmptyLinesDoNotSkip()
        {
            GameObject host = new GameObject("Dialogue lifecycle");
            GameObject label = new GameObject("Dialogue label", typeof(RectTransform));
            try
            {
                Component text = label.AddComponent(Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro", true));
                Component typing = host.AddComponent(RuntimeType("TypingText"));
                Set(typing, "dialogueText", text);
                Call(typing, "SetDialogues", new object[] { new[] { string.Empty, "두 번째 줄" } });
                yield return null;
                Call(typing, "PrintDialogue");
                Assert.That(GetPrivate(typing, "currentIndex"), Is.EqualTo(1));
                Assert.That(GetPrivate(typing, "typingCoroutine"), Is.Null);
                Call(typing, "PrintDialogue");
                host.SetActive(false);
                host.SetActive(true);
                Assert.That(GetPrivate(typing, "currentIndex"), Is.EqualTo(2));
                Assert.That(GetPrivate(typing, "typingCoroutine"), Is.Null);
                Assert.That(text.GetType().GetProperty("text").GetValue(text), Is.EqualTo("두 번째 줄"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(label);
            }
        }

        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static void Set(object target, string field, object value) => target.GetType().GetField(field).SetValue(target, value);
        private static object GetPrivate(object target, string field) => target.GetType().GetField(field,
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);
        private static object Call(object target, string method, params object[] values) => target.GetType().GetMethod(method).Invoke(target, values);
    }
}
