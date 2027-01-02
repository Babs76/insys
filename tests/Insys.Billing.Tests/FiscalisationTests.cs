/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing.Tests
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Domain;

namespace Insys.Billing.Tests;

/// <summary>
/// INT-009 (decision A-8; OQ-233 slice 11; OQ-252): where the tenant's jurisdiction requires it, a document is issued pending fiscalisation, numbered as any
/// other, and is final only once the tax authority validates it, with its fiscal reference. A type that isn't fiscalised is issued as before.
/// </summary>
public sealed class FiscalisationTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 2);
    private static readonly BillingFrequency Monthly = new("MONTHLY", 12);

    private static (BillingAccount Account, Invoice Invoice) Billed(TestNumbers numbers, decimal instalment = 254.17m)
    {
        var account = BillingAccount.OpenAccount(Guid.CreateVersion7(), Guid.CreateVersion7(), "ZAR", "DEBIT_ORDER", null, Now);
        var schedule = account.CreateSchedule("GENERAL", Guid.CreateVersion7(), "MOTOR-v1", Monthly, Today, null, instalment).Value;
        var invoice = Invoice.IssueInvoice(Guid.CreateVersion7(), numbers, account, schedule, account.DueInstalments(Today).Select(d => d.Instalment).ToList(),
            "DEBIT_ORDER", Today, Now).Done().Value;
        return (account, invoice);
    }

    [Fact]
    public void AnInvoiceOfATypeTheJurisdictionFiscalises_IsPendingAndNumbered_AndOnlyAsksForFiscalisation_INT009()
    {
        var numbers = new TestNumbers(NumberedDocumentTypes.Invoice);
        var (_, invoice) = Billed(numbers);

        invoice.Status.ShouldBe(InvoiceStatus.PendingFiscalisation);
        invoice.InvoiceNumber.ShouldBe("INV-2027-000001");
        (invoice.FiscalConnectorCode, invoice.FiscalReference).ShouldBe(("STUB", null));
        invoice.DomainEvents.OfType<InvoiceIssued>().ShouldBeEmpty("nothing downstream sees it before it is final: no collection, posting or commission");
        var request = invoice.DomainEvents.OfType<FiscalisationRequested>().Single();
        (request.DocumentId, request.DocumentType, request.DocumentNumber, request.ConnectorCode, request.Jurisdiction, request.TotalAmount)
            .ShouldBe((invoice.Id, "INVOICE", "INV-2027-000001", "STUB", "XX", 254.17m));
    }

    [Fact]
    public void AnInvoicePendingFiscalisation_TakesNoAllocation_AndIsNotCreditedOrOverdue_INT009()
    {
        var (_, invoice) = Billed(new TestNumbers(NumberedDocumentTypes.Invoice));

        invoice.ApplyAllocation(100m, Now).ShouldBe(0m);
        invoice.MarkOverdue(Today.AddDays(40), Now).ShouldBeFalse();
        invoice.RaiseCreditNote(Guid.CreateVersion7(), TestNumbers.Instance, 10m, new AdjustmentReason("OVERPAID", false), Guid.CreateVersion7(), Today, Now).Done()
            .Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        invoice.RequestCreditNote(Guid.CreateVersion7(), 10m, new AdjustmentReason("GOODWILL", true), Guid.CreateVersion7(), Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void AValidatedInvoice_IsFinalWithItsFiscalReference_IssuedToThePlatform_AndARedeliveryChangesNothing_INT009()
    {
        var (account, invoice) = Billed(new TestNumbers(NumberedDocumentTypes.Invoice));
        ((IAggregateRoot)invoice).DequeueDomainEvents();

        invoice.Fiscalised("STUB", "STUB-INV-2027-000001", Now, account.PayerPartyId, "DEBIT_ORDER", null, Now).IsSuccess.ShouldBeTrue();

        (invoice.Status, invoice.FiscalReference, invoice.FiscalisedAt, invoice.InvoiceNumber).ShouldBe((InvoiceStatus.Issued, "STUB-INV-2027-000001", Now, "INV-2027-000001"));
        var issued = invoice.DomainEvents.OfType<InvoiceIssued>().Single();
        (issued.FiscalReference, issued.PayerPartyId, issued.PaymentMethod, issued.TotalAmount).ShouldBe(("STUB-INV-2027-000001", account.PayerPartyId, "DEBIT_ORDER", 254.17m));
        invoice.Fiscalised("STUB", "STUB-INV-2027-000001", Now, account.PayerPartyId, "DEBIT_ORDER", null, Now).IsSuccess.ShouldBeTrue();
        invoice.DomainEvents.OfType<InvoiceIssued>().Count().ShouldBe(1);
        invoice.Fiscalised("STUB", "ANOTHER", Now, account.PayerPartyId, "DEBIT_ORDER", null, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        invoice.ApplyAllocation(100m, Now).ShouldBe(100m);
    }

    [Fact]
    public void AValidationFromAnotherConnector_IsRefused_INT009()
    {
        var (account, invoice) = Billed(new TestNumbers(NumberedDocumentTypes.Invoice));

        invoice.Fiscalised("OTHER", "REF-1", Now, account.PayerPartyId, "DEBIT_ORDER", null, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        invoice.Status.ShouldBe(InvoiceStatus.PendingFiscalisation);
    }

    [Fact]
    public void ACreditNoteOfATypeTheJurisdictionFiscalises_WaitsForValidation_ThenIsIssuedWithItsReference_INT009()
    {
        var numbers = new TestNumbers(NumberedDocumentTypes.CreditNote);
        var (_, invoice) = Billed(numbers);
        invoice.Status.ShouldBe(InvoiceStatus.Issued, "invoices aren't fiscalised in this jurisdiction, only credit notes");

        var credit = invoice.RaiseCreditNote(Guid.CreateVersion7(), numbers, 54.17m, new AdjustmentReason("OVERPAID", false), Guid.CreateVersion7(), Today, Now).Done().Value;

        credit.Status.ShouldBe(InvoiceStatus.PendingFiscalisation);
        credit.InvoiceNumber.ShouldBe("CRN-2027-000001");
        credit.DomainEvents.OfType<CreditNoteIssued>().ShouldBeEmpty();
        credit.DomainEvents.OfType<FiscalisationRequested>().Single().CorrectsDocumentId.ShouldBe(invoice.Id);
        invoice.Outstanding.ShouldBe(200m, "the invoice records the credit at once, so no more is collected");

        credit.Fiscalised("STUB", "STUB-CRN-2027-000001", Now, Guid.Empty, "", ("OVERPAID", invoice.Outstanding), Now).IsSuccess.ShouldBeTrue();
        credit.Status.ShouldBe(InvoiceStatus.Issued);
        var issued = credit.DomainEvents.OfType<CreditNoteIssued>().Single();
        (issued.FiscalReference, issued.InvoiceId, issued.ReasonCode, issued.TotalAmount, issued.InvoiceOutstanding).ShouldBe(("STUB-CRN-2027-000001", invoice.Id, "OVERPAID", 54.17m, 200m));
    }

    [Fact]
    public void ADocumentTypeTheJurisdictionDoesNotFiscalise_IsIssuedAsBefore_INT009()
    {
        var (_, invoice) = Billed(new TestNumbers(NumberedDocumentTypes.Receipt));

        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        (invoice.FiscalConnectorCode, invoice.FiscalReference).ShouldBe((null, null));
        invoice.DomainEvents.OfType<InvoiceIssued>().Single().FiscalReference.ShouldBeNull();
        invoice.DomainEvents.OfType<FiscalisationRequested>().ShouldBeEmpty();
    }

    [Fact]
    public void AReceiptIsFiscalisedOnlyWhereTheJurisdictionRequiresIt_AndItsPayerIsToldOnceValidated_WithTheReference_INT009()
    {
        var payer = Guid.CreateVersion7();
        var payment = new ReceivedPayment(Guid.CreateVersion7(), "PAY-0000000000000123", "PREMIUM", "EFT", "SIMULATOR", payer, Guid.CreateVersion7(), "INVOICE", Guid.CreateVersion7(),
            254.17m, "ZAR", Today, null, "MOTOR", "HQ");

        var plain = Receipt.Issue(Guid.CreateVersion7(), new TestNumbers(NumberedDocumentTypes.Invoice), payment, Today, Today, Now).Done().Value;
        plain.FiscalConnectorCode.ShouldBeNull();
        plain.DomainEvents.OfType<ReceiptNoticeDue>().Single().FiscalReference.ShouldBeNull();

        var receipt = Receipt.Issue(Guid.CreateVersion7(), new TestNumbers(NumberedDocumentTypes.Receipt), payment, Today, Today, Now).Done().Value;
        receipt.FiscalConnectorCode.ShouldBe("STUB");
        receipt.DomainEvents.OfType<ReceiptNoticeDue>().ShouldBeEmpty("the payer is told once it is final");
        receipt.DomainEvents.OfType<FiscalisationRequested>().Single().DocumentType.ShouldBe("RECEIPT");

        ReceiptFiscalisation.Record(receipt, "OTHER", "REF", Now, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        ReceiptFiscalisation.Record(plain, "STUB", "REF", Now, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        var validation = ReceiptFiscalisation.Record(receipt, "STUB", "STUB-RCT-2027-000001", Now, Now).Value;
        var notice = validation.DomainEvents.OfType<ReceiptNoticeDue>().Single();
        (notice.ReceiptId, notice.PayerPartyId, notice.FiscalReference).ShouldBe((receipt.Id, payer, "STUB-RCT-2027-000001"));
    }

    [Fact]
    public void NumbersStayUnbroken_ThroughPendingAndFinalDocuments_INT009_X5()
    {
        var numbers = new TestNumbers(NumberedDocumentTypes.Invoice);
        var (_, pending) = Billed(numbers);
        var (account, second) = Billed(numbers);
        second.Fiscalised("STUB", "STUB-2", Now, account.PayerPartyId, "DEBIT_ORDER", null, Now);

        (pending.InvoiceNumber, second.InvoiceNumber).ShouldBe(("INV-2027-000001", "INV-2027-000002"));
    }
}
