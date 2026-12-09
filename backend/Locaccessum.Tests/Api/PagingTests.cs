using FluentAssertions;
using Locaccessum.Api.Common;

namespace Locaccessum.Tests.Api;

public class PagingTests
{
    [Fact]
    public void Clamp_caps_take_at_max_and_floors_skip_at_zero()
    {
        Paging.Clamp(-5, 100000).Should().Be((0, 200));
        Paging.Clamp(0, 0).Should().Be((0, 100));
    }
}
