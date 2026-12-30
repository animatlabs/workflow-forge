using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WorkflowForge.Extensions.Validation;

namespace WorkflowForge.Extensions.Validation.Tests;

public class ValidationResultShould
{
    [Fact]
    public void NotExposeMutableErrorList_GivenSuccessSingleton()
    {
        var success = ValidationResult.Success;

        Assert.Throws<InvalidCastException>(() =>
        {
            var _ = (List<ValidationError>)success.Errors;
        });
    }

    [Fact]
    public void KeepSuccessErrorsEmpty_GivenFailedResultCreatedAfterwards()
    {
        var success = ValidationResult.Success;

        var failed = ValidationResult.Failure("later failure");

        Assert.Empty(success.Errors);
        Assert.Single(failed.Errors);
    }

    [Fact]
    public void ExposeReadOnlyCollection_GivenAnyResult()
    {
        Assert.IsType<ReadOnlyCollection<ValidationError>>(ValidationResult.Success.Errors);
        Assert.IsType<ReadOnlyCollection<ValidationError>>(ValidationResult.Failure("boom").Errors);
    }

    [Fact]
    public void CopyErrors_GivenConstructorReceivesMutableList()
    {
        var errors = new List<ValidationError> { new ValidationError("field", "first") };
        var result = new ValidationResult(false, errors);

        errors.Add(new ValidationError("field", "second"));

        Assert.Single(result.Errors);
    }
}
