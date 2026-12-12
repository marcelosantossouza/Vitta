using Vitta.Domain.Users;

namespace Vitta.Domain.UnitTests;

public class UserPhoneTests
{
    [Theory]
    [InlineData("(11) 98765-4321", "11987654321")]
    [InlineData("+55 11 98765-4321", "5511987654321")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void SetPhone_KeepsOnlyDigits_OrClears(string? input, string? expected)
    {
        var user = User.Create("Ana", "ana@x.com").Value;
        Assert.True(user.SetPhone(input).IsSuccess);
        Assert.Equal(expected, user.Phone);
    }

    [Theory]
    [InlineData("1234")]
    [InlineData("12345678901234")]
    public void SetPhone_RejectsWrongLength(string input) =>
        Assert.True(User.Create("Ana", "ana@x.com").Value.SetPhone(input).IsFailure);
}
