using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class CharacterSpriteAnimationTests
    {
        [TestCase("소녀", 10, "Female", "FLittle")]
        [TestCase("소녀", 15, "Female", "FMiddle")]
        [TestCase("소녀", 19, "Female", "FBig")]
        [TestCase("소년", 10, "Male", "MLittle")]
        [TestCase("소년", 15, "Male", "MMiddle")]
        [TestCase("소년", 19, "Male", "MBig")]
        public void EveryAppearance_PlaysItsOwnDirectionalAndIdleFrames(
            string gender, int age, string folder, string appearance)
        {
            GameObject host = new GameObject("Sprite playback", typeof(SpriteRenderer), typeof(Animator));
            try
            {
                Component playback = host.AddComponent(RuntimeType("CharacterSpriteAnimation"));
                object character = Activator.CreateInstance(RuntimeType("Character"));
                Set(character, "gender", gender);
                Set(character, "age", age);
                Assert.That(Call(playback, "LoadAppearance", character), Is.True);
                Assert.That(host.GetComponent<Animator>().enabled, Is.False);

                AssertMotion(playback, host, Vector2.down, folder, appearance, "WalkFront", false);
                AssertMotion(playback, host, Vector2.up, folder, appearance, "WalkBack", false);
                AssertMotion(playback, host, Vector2.left, folder, appearance, "WalkSide", false);
                AssertMotion(playback, host, Vector2.right, folder, appearance, "WalkSide", true);
                Type idleType = RuntimeType("CharacterIdleAction");
                foreach (string action in new[] { "Reading", "Cleaning" })
                {
                    Call(playback, "PlayIdle", Enum.Parse(idleType, action));
                    Sprite[] frames = Resources.LoadAll<Sprite>("Character/Player/" + folder + "/" + appearance + action);
                    Assert.That(frames.Length, Is.EqualTo(8), appearance + action);
                    Sprite firstFrame = host.GetComponent<SpriteRenderer>().sprite;
                    Assert.That(frames, Does.Contain(firstFrame));
                    Call(playback, "Advance", 1f / 12f + 0.001f);
                    Assert.That(host.GetComponent<SpriteRenderer>().sprite, Is.Not.SameAs(firstFrame));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test]
        public void ChangingAppearance_ReplacesFramesAndStopsOnTheCurrentFacing()
        {
            GameObject host = new GameObject("Changed sprite playback", typeof(SpriteRenderer));
            try
            {
                Component playback = host.AddComponent(RuntimeType("CharacterSpriteAnimation"));
                object character = Activator.CreateInstance(RuntimeType("Character"));
                Set(character, "gender", "소녀"); Set(character, "age", 10);
                Call(playback, "LoadAppearance", character);
                Call(playback, "PlayMovement", Vector2.right);
                Call(playback, "Advance", 0.2f);
                Set(character, "gender", "소년"); Set(character, "age", 19);
                Call(playback, "LoadAppearance", character);
                SpriteRenderer renderer = host.GetComponent<SpriteRenderer>();
                Assert.That(renderer.sprite.name, Does.StartWith("MBigWalkFront_"));
                Assert.That(renderer.flipX, Is.False);
                Call(playback, "PlayMovement", Vector2.up);
                Call(playback, "Advance", 0.2f);
                Call(playback, "PlayMovement", Vector2.zero);
                Sprite stoppedFrame = renderer.sprite;
                Assert.That(stoppedFrame.name, Does.StartWith("MBigWalkBack_"));
                Call(playback, "Advance", 3f);
                Assert.That(renderer.sprite, Is.SameAs(stoppedFrame));
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void AssertMotion(Component playback, GameObject host, Vector2 direction,
            string folder, string appearance, string action, bool flipX)
        {
            Call(playback, "PlayMovement", Vector2.zero);
            Call(playback, "PlayMovement", direction);
            Sprite[] frames = Resources.LoadAll<Sprite>("Character/Player/" + folder + "/" + appearance + action);
            Assert.That(frames.Length, Is.EqualTo(8), appearance + action);
            SpriteRenderer renderer = host.GetComponent<SpriteRenderer>();
            Sprite firstFrame = renderer.sprite;
            Assert.That(frames, Does.Contain(firstFrame));
            Assert.That(renderer.flipX, Is.EqualTo(flipX));
            Call(playback, "Advance", 1f / 12f + 0.001f);
            Assert.That(renderer.sprite, Is.Not.SameAs(firstFrame));
            Assert.That(frames, Does.Contain(renderer.sprite));
        }

        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static void Set(object target, string field, object value) => target.GetType().GetField(field).SetValue(target, value);
        private static object Call(object target, string method, params object[] values) =>
            target.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance).Invoke(target, values);
    }
}
