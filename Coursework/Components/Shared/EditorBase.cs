using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Components;

namespace Coursework.Components.Shared;

public abstract class EditorBase : ComponentBase
{
    protected string? Error, Notice;

    protected void Run(Action action, string? success = null)
    {
        Error = Notice = null;
        try
        {
            action();
            Notice = success;
        }
        catch (ValidationException ex) { Error = ex.Message; }
        catch (UnauthorizedAccessException) { Error = "Sign in to continue."; }
        catch (Exception) { Error = "Unable to complete this operation. Check the selection and database access."; }
    }
}
