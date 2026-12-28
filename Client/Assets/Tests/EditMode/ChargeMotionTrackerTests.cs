using Incheol.Utils;
using NUnit.Framework;
using UnityEngine;

namespace Incheol.Tests
{
    public class ChargeMotionTrackerTests
    {
        private const float Frame = 0.02f;

        // speed(m/s)로 seconds 동안 움직이며, 끝났다고 판단하면 그 시각을 돌려준다(끝나지 않으면 -1).
        private static float Run(ChargeMotionTracker tracker, ref Vector3 position, float speed, float seconds)
        {
            for (float t = Frame; t <= seconds; t += Frame)
            {
                position.z += speed * Frame;
                if (tracker.Tick(position, Frame))
                {
                    return t;
                }
            }

            return -1f;
        }

        [Test]
        public void 움직이다_멈추면_곧_끝난다()
        {
            var position = Vector3.zero;
            var tracker = new ChargeMotionTracker(position, 1.5f);

            Assert.AreEqual(-1f, Run(tracker, ref position, 14f, 0.6f));
            Assert.That(Run(tracker, ref position, 0f, 1f), Is.InRange(0.08f, 0.14f));
        }

        [Test]
        public void 한_번도_움직이지_못하면_잠시_뒤에_끝난다()
        {
            var position = Vector3.zero;
            var tracker = new ChargeMotionTracker(position, 1.5f);

            Assert.That(Run(tracker, ref position, 0f, 1f), Is.InRange(0.38f, 0.44f));
        }

        [Test]
        public void 돌진_전의_느린_미끄러짐은_이동으로_치지_않는다()
        {
            var position = Vector3.zero;
            var tracker = new ChargeMotionTracker(position, 1.5f);

            Assert.AreEqual(-1f, Run(tracker, ref position, 1f, 0.2f));
            Assert.IsFalse(tracker.IsMoving);
            Assert.AreEqual(-1f, Run(tracker, ref position, 14f, 0.3f));
            Assert.IsTrue(tracker.IsMoving);
        }

        [Test]
        public void 계속_움직여도_최대_시간에는_끝난다()
        {
            var position = Vector3.zero;
            var tracker = new ChargeMotionTracker(position, 0.5f);

            Assert.That(Run(tracker, ref position, 14f, 2f), Is.InRange(0.48f, 0.54f));
        }
    }
}
