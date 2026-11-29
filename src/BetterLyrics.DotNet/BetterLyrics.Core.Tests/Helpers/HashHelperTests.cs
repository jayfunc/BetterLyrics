using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class HashHelperTests
{
    [TestMethod]
    public void GetSafeHash_IsDeterministic()
    {
        Assert.AreEqual(
            HashHelper.GetSafeHash("Artist - Song", 0),
            HashHelper.GetSafeHash("Artist - Song", 0));
    }

    [TestMethod]
    public void GetSafeHash_StaysWithinRequestedRange()
    {
        foreach (var value in new[] { "", "a", "周杰伦 - 晴天", new string('x', 4096) })
        {
            var hash = HashHelper.GetSafeHash(value, 1000);
            Assert.IsGreaterThanOrEqualTo(1000, hash, value);
            Assert.IsLessThan(int.MaxValue, hash, value);
        }
    }

    [TestMethod]
    public void GetSafeHash_DifferentInputsUsuallyDiffer()
    {
        Assert.AreNotEqual(
            HashHelper.GetSafeHash("Artist A - Song", 0),
            HashHelper.GetSafeHash("Artist B - Song", 0));
    }
}