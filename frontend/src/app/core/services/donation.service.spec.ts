import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { environment } from '../../../environments/environment';
import { DonationService } from './donation.service';

describe('DonationService', () => {
  let service: DonationService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    service = TestBed.inject(DonationService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('createCheckout posts guest NameAndComment payload to /api/donations/checkout', () => {
    let donationId = '';
    service.createCheckout({
      postId: 'post-1',
      amount: 50,
      visibility: 'NameAndComment',
      guestName: 'Guest Layla',
      supporterComment: 'Stay strong!'
    }).subscribe((res) => {
      donationId = res.donationId;
    });

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/donations/checkout`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body.visibility).toBe('NameAndComment');
    expect(req.request.body.guestName).toBe('Guest Layla');
    req.flush({
      donationId: 'don-1',
      gatewayPaymentId: 'pi_1',
      checkoutUrl: 'https://pay.test/pi_1',
      clientSecret: 'sec',
      amount: 50,
      currency: 'USD',
      status: 'Pending'
    });

    expect(donationId).toBe('don-1');
  });

  it('getMyDonations fetches /api/donations/me', () => {
    service.getMyDonations().subscribe();
    const req = httpMock.expectOne(`${environment.apiBaseUrl}/donations/me`);
    expect(req.request.method).toBe('GET');
    req.flush([]);
  });

  it('createCheckout forwards explicit paymentMethod', () => {
    service.createCheckout({
      postId: 'post-2',
      amount: 75,
      visibility: 'Secret',
      paymentMethod: 'BankTransferPis'
    }).subscribe();

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/donations/checkout`);
    expect(req.request.body.paymentMethod).toBe('BankTransferPis');
    req.flush({
      donationId: 'don-2',
      gatewayPaymentId: 'pis_pay_1',
      checkoutUrl: 'https://pay.truelayer-sandbox.com?payment_id=pis_pay_1',
      clientSecret: 'sec',
      amount: 75,
      currency: 'USD',
      status: 'Pending',
      paymentMethod: 'BankTransferPis'
    });
  });
});
