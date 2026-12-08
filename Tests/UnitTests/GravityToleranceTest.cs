using System.Xml;

using Nova.Common;

using NUnit.Framework;

namespace Nova.Tests.UnitTests
{
    [TestFixture]
    public class GravityToleranceTest
    {
        /// <summary>
        /// Legacy race files (GameFiles/Races/*.race) store gravity in &lt;Min&gt;/&lt;Max&gt; on a
        /// linear 0-10 scale: Humanoid's 1.5 / 8.5 means bar clicks 15 / 85, the same range that
        /// DefaultRaces/Humanoid.race stores as MinInternal / MaxInternal. Guards against reading
        /// those numbers as real gravity in g (which would turn 1.5 into click 62).
        /// </summary>
        [Test]
        public void LegacyMinMaxIsTenthsOfTheBar()
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml("<GravityTolerance><Min>1.5</Min><Max>8.5</Max></GravityTolerance>");

            GravityTolerance tolerance = new GravityTolerance();
            tolerance.FromXml(doc.DocumentElement);

            Assert.AreEqual(15, tolerance.MinimumValue);
            Assert.AreEqual(85, tolerance.MaximumValue);
        }
    }
}
