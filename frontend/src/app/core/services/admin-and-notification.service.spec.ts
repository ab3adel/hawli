import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { environment } from '../../../environments/environment';
import { AdminService } from './admin.service';
import { NotificationService } from './notification.service';

describe('NotificationService & AdminService', () => {
  let notifService: NotificationService;
  let adminService: AdminService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    notifService = TestBed.inject(NotificationService);
    adminService = TestBed.inject(AdminService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('NotificationService updates unreadCount signal on fetch and markAsRead', () => {
    notifService.getNotifications(false, 1, 20).subscribe();
    const getReq = httpMock.expectOne(`${environment.apiBaseUrl}/notifications?unreadOnly=false&page=1&pageSize=20`);
    getReq.flush({
      items: [{ id: 'n1', type: 'post.created', title: 'Live', body: 'Body', isRead: false, createdAt: '' }],
      unreadCount: 1,
      totalCount: 1
    });
    expect(notifService.unreadCount()).toBe(1);

    notifService.markAsRead('n1').subscribe();
    const patchReq = httpMock.expectOne(`${environment.apiBaseUrl}/notifications/n1/read`);
    expect(patchReq.request.method).toBe('PATCH');
    patchReq.flush({ id: 'n1', type: 'post.created', title: 'Live', body: 'Body', isRead: true, createdAt: '' });
    expect(notifService.unreadCount()).toBe(0);
  });

  it('AdminService calls approveCharity and rejectCharity endpoints', () => {
    adminService.approveCharity('c1').subscribe();
    const appReq = httpMock.expectOne(`${environment.apiBaseUrl}/admin/charities/c1/approve`);
    expect(appReq.request.method).toBe('POST');
    appReq.flush({ status: 'approved' });

    adminService.rejectCharity('c2', 'Invalid document').subscribe();
    const rejReq = httpMock.expectOne(`${environment.apiBaseUrl}/admin/charities/c2/reject`);
    expect(rejReq.request.method).toBe('POST');
    expect(rejReq.request.body).toEqual({ reason: 'Invalid document' });
    rejReq.flush({ status: 'rejected' });
  });
});
