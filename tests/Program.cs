using XIVHeadless;

if (args is ["--compact-fixture", var directory])
{
    CompactTests.CreateFixture(directory);
    return;
}

int count = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    count++;
}

await ProtocolTests.Verify(Check);
RenderLeaseTests.Verify(Check);
PreviewTests.Verify(Check);
#if TEST_CONDITIONS
IdleConditionsTests.Verify(Check);
#endif
WorldTests.Verify(Check);
TerrainTests.Verify(Check, args is [var mapKey] ? mapKey : null);
await SessionTests.Verify(Check);
await DrawCheckTests.Verify(Check);
CompactTests.Verify(Check);
Console.WriteLine($"{count} checks passed");
