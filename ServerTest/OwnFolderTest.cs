using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Hosting;
using System;
using System.IO;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class OwnFolderTest
    {
        [TestMethod, Timeout(10000)]
        public async Task AServerThatCannotSaveTriesAgainUntilItCan()
        {
            var tries = 0;
            await OwnFolder.StopWhenAskedAsync(() => true, () => ++tries switch
            {
                1 => throw new IOException("No space left on device"),
                2 => Task.FromException(new IOException("No space left on device")),
                _ => Task.CompletedTask
            }, TimeSpan.FromMilliseconds(10));
            Assert.AreEqual(3, tries);
        }
    }
}
