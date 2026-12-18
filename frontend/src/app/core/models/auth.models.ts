export type UserRole = 'User' | 'Admin';
export type UserType = 'Individual' | 'Charity';
export type CharityStatus = 'Pending' | 'Approved' | 'Rejected' | null;
export type PayoutStatus = 'NotConnected' | 'Pending' | 'Verified';

export interface AuthUser {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  userType: UserType;
  charityStatus: CharityStatus;
  status: 'Active' | 'Banned';
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  user: AuthUser;
}

export interface RegisterRequest {
  email: string;
  password: string;
  fullName: string;
  userType: UserType;
  bio?: string;
  contactPhone?: string;
  contactEmail?: string;
  studyInfo?: string;
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface SocialLink {
  platform: 'LinkedIn' | 'X' | 'Facebook' | 'Instagram' | 'Website';
  url: string;
}

export interface PublicProfile {
  id: string;
  fullName: string;
  bio?: string;
  contactPhone?: string;
  contactEmail?: string;
  studyInfo?: string;
  userType: UserType;
  isVerifiedCharity: boolean;
  charityStatus?: CharityStatus;
  followerCount?: number;
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
  socialLinks: SocialLink[];
  createdAt: string;
}

export interface MyProfile {
  id: string;
  email: string;
  fullName: string;
  bio?: string;
  contactPhone?: string;
  contactEmail?: string;
  studyInfo?: string;
  role: UserRole;
  userType: UserType;
  isVerifiedCharity: boolean;
  charityStatus?: CharityStatus;
  followerCount: number;
  status: 'Active' | 'Banned';
  payoutAccountId?: string;
  payoutStatus: PayoutStatus;
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
  socialLinks: SocialLink[];
  createdAt: string;
}

export interface UpdateProfileRequest {
  fullName: string;
  bio?: string;
  contactPhone?: string;
  contactEmail?: string;
  studyInfo?: string;
  paypalLink?: string;
  bankIban?: string;
  bankDetails?: string;
}

export interface PayoutOnboardingResponse {
  payoutAccountId: string;
  payoutStatus: PayoutStatus;
  onboardingUrl: string;
}

export interface DocumentUploadUrlResponse {
  uploadUrl: string;
  storageKey: string;
  expiresAt: string;
}

export interface CharityDocument {
  id: string;
  documentType: 'Registration' | 'Authorization' | 'TaxExempt' | 'Other';
  storageKey: string;
  status: 'Pending' | 'Approved' | 'Rejected';
  rejectionReason?: string;
  createdAt: string;
}

export interface ApprovedCharity {
  id: string;
  fullName: string;
  bio?: string;
  followerCount: number;
  isVerifiedCharity: boolean;
  createdAt: string;
}
