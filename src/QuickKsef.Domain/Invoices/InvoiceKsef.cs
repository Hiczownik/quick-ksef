using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

/// <summary>Where an issued invoice is on its way into KSeF.</summary>
public enum KsefStatus
{
    /// <summary>Issued, not sent yet.</summary>
    NotSent,

    /// <summary>Queued: a background job is sending it.</summary>
    Sending,

    /// <summary>KSeF received it and is processing it; the KSeF number comes later.</summary>
    Sent,

    /// <summary>Accepted with a KSeF number: the invoice now legally exists in KSeF.</summary>
    Accepted,

    /// <summary>KSeF rejected it (e.g. a duplicate number). Final: fix it with a correction invoice.</summary>
    Rejected,

    /// <summary>KSeF couldn't be reached. Nothing was received, so it can be sent again.</summary>
    SendFailed,
}

public static class KsefErrors
{
    public static readonly Error NotConnected = new(
        "Ksef.NotConnected",
        "Connect your company to KSeF first (company profile).",
        ErrorType.Conflict);

    public static readonly Error AlreadySent = new(
        "Ksef.AlreadySent",
        "This invoice is already in KSeF or on its way there.",
        ErrorType.Conflict);

    public static readonly Error NoUpo = new(
        "Ksef.NoUpo",
        "The confirmation of receipt (UPO) is available once KSeF has accepted the invoice.",
        ErrorType.NotFound);
}
