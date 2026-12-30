namespace TechieRag.Terminals.Pty;

/// <summary>The steps that put a suspended Windows child into a kill-on-close job before it runs (REQ-FN-075).</summary>
internal interface IChildContainment
{
    /// <summary>Creates the job object.</summary>
    /// <returns>False when Windows refused.</returns>
    bool CreateJob();

    /// <summary>Sets kill-on-job-close.</summary>
    /// <returns>False when Windows refused.</returns>
    bool ConfigureJob();

    /// <summary>Assigns the suspended child to the job.</summary>
    /// <returns>False when Windows refused.</returns>
    bool AssignToJob();

    /// <summary>Lets the child run.</summary>
    /// <returns>False when Windows refused.</returns>
    bool Resume();

    /// <summary>Ends the child and releases what was made for it.</summary>
    void EndChild();

    /// <summary>The last system error, in words.</summary>
    /// <returns>The message.</returns>
    string LastError();
}

/// <summary>Runs the containment steps in order; a child that cannot be contained never runs.</summary>
internal static class ChildContainment
{
    /// <summary>Creates, configures and assigns the job, then resumes the child. On any failure the child is ended and
    /// the start fails, so no process outside a kill-on-close job is ever left running.</summary>
    /// <param name="steps">The steps.</param>
    /// <exception cref="TerminalStartException">When a step fails.</exception>
    public static void Contain(IChildContainment steps)
    {
        Step(steps, steps.CreateJob, "create the job object");
        Step(steps, steps.ConfigureJob, "configure the job object");
        Step(steps, steps.AssignToJob, "assign the program to the job object");
        Step(steps, steps.Resume, "resume the program");
    }

    private static void Step(IChildContainment steps, Func<bool> step, string what)
    {
        if (step())
        {
            return;
        }

        var error = steps.LastError();
        steps.EndChild();
        throw new TerminalStartException($"Windows could not {what} ({error}); the program was ended before it ran.");
    }
}
