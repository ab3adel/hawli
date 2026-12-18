import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export type DonationVisibility = 'Secret' | 'NameOnly' | 'NameAndComment';
export type PaymentMethod = 'Card' | 'PayPal' | 'BankTransferPis';

export interface CreateCheckoutRequest {
  postId: string;
  amount: number;
  visibility: DonationVisibility;
  guestName?: string;
  guestEmail?: string;
  supporterComment?: string;
  paymentMethod?: PaymentMethod;
}

export interface CheckoutSessionResponse {
  donationId: string;
  gatewayPaymentId: string;
  checkoutUrl: string;
  clientSecret: string;
  amount: number;
  currency: string;
  status: string;
  paymentMethod?: PaymentMethod | string;
}

export interface MyDonation {
  id: string;
  postId: string;
  postTitle?: string;
  amount: number;
  currency: string;
  isAnonymous: boolean;
  supporterComment?: string;
  status: string;
  createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class DonationService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  createCheckout(payload: CreateCheckoutRequest): Observable<CheckoutSessionResponse> {
    return this.http.post<CheckoutSessionResponse>(`${this.api}/donations/checkout`, payload);
  }

  capturePayPalOrder(orderId: string): Observable<{ donationId: string; postId: string; status: string }> {
    return this.http.post<{ donationId: string; postId: string; status: string }>(
      `${this.api}/donations/paypal/capture`,
      { orderId }
    );
  }

  getMyDonations(): Observable<MyDonation[]> {
    return this.http.get<MyDonation[]>(`${this.api}/donations/me`);
  }
}
