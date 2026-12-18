import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { environment } from '../../../environments/environment';
import { CheckoutComponent } from './checkout.component';

describe('CheckoutComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  function setup(queryMethod?: string): void {
    TestBed.configureTestingModule({
      imports: [CheckoutComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ postId: 'post-1' }),
              queryParamMap: convertToParamMap(queryMethod ? { method: queryMethod } : {})
            }
          }
        }
      ]
    });
    httpMock = TestBed.inject(HttpTestingController);
  }

  it('shows PayPal and Instant Bank Transfer methods from campaign and preselects query method', async () => {
    setup('BankTransferPis');
    const fixture = TestBed.createComponent(CheckoutComponent);
    fixture.detectChanges();

    const postReq = httpMock.expectOne(`${environment.apiBaseUrl}/posts/post-1`);
    postReq.flush({
      id: 'post-1',
      creatorId: 'creator-1',
      creatorName: 'Hope Org',
      creatorType: 'Charity',
      isVerifiedCharity: true,
      title: 'Medical Relief',
      description: 'Aid',
      goalAmount: 1000,
      raisedAmount: 100,
      currency: 'EUR',
      donorCount: 2,
      shareCount: 0,
      status: 'Active',
      hasVerifiedPayout: false,
      paypalLink: 'https://paypal.me/hopeorg',
      bankIban: 'DE89370400440532013000',
      media: [],
      createdAt: new Date().toISOString()
    });

    await fixture.whenStable();
    fixture.detectChanges();

    const comp = fixture.componentInstance;
    expect(comp.availableMethods().map((m) => m.id)).toEqual(['Card', 'PayPal', 'BankTransferPis']);
    expect(comp.paymentMethod).toBe('BankTransferPis');

    comp.visibility = 'Secret';
    comp.submit();

    const checkoutReq = httpMock.expectOne(`${environment.apiBaseUrl}/donations/checkout`);
    expect(checkoutReq.request.body.paymentMethod).toBe('BankTransferPis');
    checkoutReq.flush({
      donationId: 'don-1',
      gatewayPaymentId: 'pis_pay_123',
      checkoutUrl: 'https://pay.truelayer-sandbox.com?payment_id=pis_pay_123',
      clientSecret: 'sec',
      amount: 25,
      currency: 'EUR',
      status: 'Pending',
      paymentMethod: 'BankTransferPis'
    });

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Authorize Bank Transfer');
  });
});
