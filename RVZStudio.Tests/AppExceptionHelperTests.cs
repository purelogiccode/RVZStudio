using Xunit;

namespace RVZStudio.Tests;

public class AppExceptionHelperTests
{
    [Fact]
    public void IsOutOfMemoryExceptionReturnsTrueForDirectOutOfMemory()
    {
        Assert.True(App.IsOutOfMemoryException(new OutOfMemoryException()));
    }

    [Fact]
    public void IsOutOfMemoryExceptionReturnsTrueForAggregateContainingOutOfMemory()
    {
        var aggregate = new AggregateException(new InvalidOperationException(), new OutOfMemoryException());

        Assert.True(App.IsOutOfMemoryException(aggregate));
    }

    [Fact]
    public void IsOutOfMemoryExceptionReturnsTrueForNestedAggregateContainingOutOfMemory()
    {
        var nested = new AggregateException(new OutOfMemoryException());
        var outer = new AggregateException("outer", new InvalidOperationException("inner"), nested);

        Assert.True(App.IsOutOfMemoryException(outer));
    }

    [Fact]
    public void IsOutOfMemoryExceptionReturnsTrueForWrappedOutOfMemory()
    {
        var wrapped = new InvalidOperationException("wrapper", new OutOfMemoryException());

        Assert.True(App.IsOutOfMemoryException(wrapped));
    }

    [Fact]
    public void IsOutOfMemoryExceptionReturnsFalseForOtherExceptions()
    {
        Assert.False(App.IsOutOfMemoryException(new InvalidOperationException()));
        Assert.False(App.IsOutOfMemoryException(new AggregateException(new IOException())));
        Assert.False(App.IsOutOfMemoryException(null));
    }
}
