export interface PostMedia {
  id: string;
  mediaType: 'Image' | 'Video';
  storageKey: string;
  url: string;
  sortOrder: number;
}

export interface PostSummary {
  id: string;
  creatorId: string;
  creatorName: string;
  creatorType: 'Individual' | 'Charity';
  isVerifiedCharity: boolean;
  title?: string;
  description: string;
  goalAmount: number;
  raisedAmount: number;
  currency: string;
  donorCount: number;
  shareCount: number;
  deadline?: string;
  status: 'Active' | 'Completed' | 'Closed' | 'Deleted';
  hasVerifiedPayout: boolean;
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
  media: PostMedia[];
  createdAt: string;
}

export interface PagedPostsResponse {
  items: PostSummary[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface MediaUploadUrlResponse {
  uploadUrl: string;
  publicUrl: string;
  storageKey: string;
  mediaType: 'Image' | 'Video';
  expiresAt: string;
}

export interface PostMediaItemInput {
  objectKey: string;
  contentType: string;
  sizeBytes: number;
  sortOrder: number;
}

export interface SubmitPostRequest {
  story: string;
  goalAmount: number;
  currency?: string;
  title?: string;
  deadline?: string;
  mediaItems?: PostMediaItemInput[];
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
}

export interface SubmitPostResponse {
  submissionId: string;
  status: string;
}

export interface CampaignComment {
  id: string;
  postId: string;
  authorId?: string;
  authorDisplayName: string;
  isVerifiedDonorComment: boolean;
  content: string;
  createdAt: string;
}

export interface PublicDonation {
  id: string;
  donorDisplayName: string;
  amount: number;
  currency: string;
  isAnonymous: boolean;
  supporterComment?: string;
  createdAt: string;
}
