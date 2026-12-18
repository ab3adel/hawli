import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { switchMap } from 'rxjs';
import { CharityDocument } from '../../core/models/auth.models';
import { ProfileService } from '../../core/services/profile.service';

@Component({
  selector: 'app-charity-verification',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="card verification-card">
      <h1>Charity Verification Documents</h1>
      <p class="muted">
        Upload official registration or authorization documents (PDF, JPEG, PNG). Files are stored privately and reviewed by Hawli Admins.
      </p>

      @if (message()) {
        <div class="alert alert-info">{{ message() }}</div>
      }

      <form (ngSubmit)="uploadAndSubmit()" class="upload-box">
        <label class="field">
          <span>Document Type</span>
          <select name="documentType" [(ngModel)]="documentType">
            <option value="Registration">Registration Certificate</option>
            <option value="Authorization">Government Authorization</option>
            <option value="TaxExempt">Tax-Exempt Status</option>
            <option value="Other">Other Proof</option>
          </select>
        </label>

        <label class="field">
          <span>Select File</span>
          <input type="file" accept=".pdf,.png,.jpg,.jpeg" (change)="onFileSelected($event)" />
        </label>

        <button class="btn btn-primary" type="submit" [disabled]="!selectedFile() || uploading()">
          {{ uploading() ? 'Uploading...' : 'Upload & Submit for Review' }}
        </button>
      </form>

      <h2>Submitted Documents</h2>
      @for (doc of documents(); track doc.id) {
        <div class="doc-row">
          <div>
            <strong>{{ doc.documentType }}</strong>
            <div class="muted">{{ doc.storageKey }}</div>
            @if (doc.rejectionReason) {
              <div class="alert alert-error" style="margin-top:0.5rem;">
                Rejection reason: {{ doc.rejectionReason }}
              </div>
            }
          </div>
          <span class="badge" [class.badge-success]="doc.status === 'Approved'" [class.badge-warn]="doc.status === 'Pending'">
            {{ doc.status }}
          </span>
        </div>
      } @empty {
        <p class="muted">No verification documents submitted yet.</p>
      }
    </div>
  `,
  styles: [`
    .verification-card { max-width: 760px; margin: 1.5rem auto; }
    .upload-box { border: 1px dashed var(--border); padding: 1.25rem; border-radius: 10px; margin: 1.25rem 0; }
    .doc-row { display: flex; justify-content: space-between; align-items: flex-start; padding: 0.9rem 0; border-bottom: 1px solid var(--border); }
  `]
})
export class CharityVerificationComponent implements OnInit {
  private readonly profileService = inject(ProfileService);

  readonly documents = signal<CharityDocument[]>([]);
  readonly selectedFile = signal<File | null>(null);
  readonly uploading = signal(false);
  readonly message = signal<string | null>(null);
  documentType: CharityDocument['documentType'] = 'Registration';

  ngOnInit(): void {
    this.loadDocs();
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFile.set(input.files?.[0] ?? null);
  }

  uploadAndSubmit(): void {
    const file = this.selectedFile();
    if (!file) return;

    this.uploading.set(true);
    this.message.set(null);

    this.profileService.createDocumentUploadUrl(file.name, file.type || 'application/pdf').pipe(
      switchMap((presign) =>
        this.profileService.uploadToPresignedUrl(presign.uploadUrl, file).pipe(
          switchMap(() => this.profileService.submitDocument(this.documentType, presign.storageKey))
        )
      )
    ).subscribe({
      next: () => {
        this.message.set('Document uploaded and submitted for Admin review.');
        this.selectedFile.set(null);
        this.uploading.set(false);
        this.loadDocs();
      },
      error: (err) => {
        this.message.set(err?.error?.error || 'Upload failed. Ensure MinIO is running or check file type.');
        this.uploading.set(false);
      }
    });
  }

  private loadDocs(): void {
    this.profileService.getMyDocuments().subscribe((docs) => this.documents.set(docs));
  }
}
