using System.IO;
using FM24Assistant.Services.Memory;
using Xunit;

namespace FM24Assistant.Tests;

public sealed class MemoryEngineTests
{
    [Fact]
    public void AobScanner_ShouldMatchWildcardBytePattern()
    {
        byte[] memory = [0x00, 0x90, 0x48, 0x8B, 0x05, 0xAA, 0xBB, 0xCC, 0xDD, 0x48, 0x85, 0xC0, 0x74];
        var pattern = FmMemoryEngine.ParseAobPattern("48 8B 05 ?? ?? ?? ?? 48 85 C0");

        int idx = FmMemoryEngine.IndexOfPattern(memory, pattern);
        Assert.Equal(2, idx);
    }

    [Fact]
    public void OffsetProfileService_ShouldImportCheatEngineTable_AndReverseOffsets()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"fm24_ct_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var ctPath = Path.Combine(tempDir, "FM24_24_4_Steam.ct");
            File.WriteAllText(ctPath, """
                <?xml version="1.0" encoding="utf-8"?>
                <CheatTable>
                  <CheatEntries>
                    <CheatEntry>
                      <Description>"Match Minute Clock"</Description>
                      <Address>"fm.exe"+04A8F120</Address>
                      <Offsets>
                        <Offset>10C</Offset>
                        <Offset>40</Offset>
                        <Offset>18</Offset>
                      </Offsets>
                    </CheatEntry>
                    <CheatEntry>
                      <Description>"Home Score Goals"</Description>
                      <Address>"fm.exe"+04A8F120</Address>
                      <Offsets>
                        <Offset>114</Offset>
                        <Offset>40</Offset>
                        <Offset>18</Offset>
                      </Offsets>
                    </CheatEntry>
                  </CheatEntries>
                </CheatTable>
                """);

            var svc = new OffsetProfileService(tempDir);
            var (profile, count) = svc.ImportFromCheatTable(ctPath);

            Assert.Equal(2, count);
            Assert.Equal("FM24_24_4_Steam", profile.BuildName);
            Assert.True(profile.PointerChains.ContainsKey("match_minute"));
            Assert.Equal(0x04A8F120, profile.PointerChains["match_minute"].ParseBaseOffset());
            // Reversed from bottom-up CE format [10C, 40, 18] -> top-down [18, 40, 10C]
            Assert.Equal([0x18L, 0x40L, 0x10CL], profile.PointerChains["match_minute"].ParseOffsets());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
