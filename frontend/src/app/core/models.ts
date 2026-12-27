export type Role = 'Admin' | 'Receptionist' | 'Nurse' | 'Doctor' | 'Technician' | 'Pharmacist' | 'Cashier';
export type Gender = 'Male' | 'Female' | 'Other';

export interface Insurance { number: string; validFrom: string; validTo: string; coveragePercent?: number }
export interface Patient {
  id: string; code: string; fullName: string; dateOfBirth: string; gender: Gender; citizenId: string | null;
  phone: string | null; address: string | null; allergies: string[]; insurance: Insurance | null;
}
export interface EncounterSummary {
  id: string; code: string; patientId: string; patientCode: string; patientName: string; dateOfBirth: string; gender: Gender;
  departmentName: string; reason: string; isEmergency: boolean; coveragePercent: number; status: string;
  registeredAt: string; doctorName: string | null; primaryDiagnosis: string | null;
}
export interface Vitals {
  temperature: number | null; pulse: number | null; systolic: number | null; diastolic: number | null;
  respiratoryRate: number | null; spO2: number | null; heightCm: number | null; weightKg: number | null; bmi?: number | null;
}
export interface Diagnosis { icdCode: string; name: string; isPrimary: boolean }
export interface ServiceOrder {
  id: string; serviceCode: string; serviceName: string; category: string; quantity: number; status: string; requiresPrepayment: boolean;
  orderedBy: string; orderedAt: string; result: string | null; conclusion: string | null; performedBy?: string; performedAt?: string;
}
export interface Prescription {
  id: string; code: string; doctorName: string; status: string; cancelReason: string | null; advice: string | null;
  allergyOverrideReason: string | null; issuedAt: string;
  items: { drugCode: string; drugName: string; unit: string; quantity: number; dosage: string }[];
}
export interface EncounterDetail {
  id: string; code: string; patient: Patient; departmentName: string; reason: string; isEmergency: boolean; coveragePercent: number;
  insuranceNumber: string | null; status: string; registeredAt: string; doctorName: string | null; vitals: Vitals | null;
  history: string | null; physicalExam: string | null; treatmentPlan: string | null; diagnoses: Diagnosis[]; orders: ServiceOrder[];
  prescriptions: Prescription[]; signedBy: string | null; signedAt: string | null; contentHash: string | null; signatureValid: boolean | null;
  addenda: { content: string; author: string; createdAt: string }[];
}
export interface WorklistItem extends ServiceOrder { encounterCode: string; patientCode: string; patientName: string }
export interface Catalogs {
  departments: { code: string; name: string }[];
  services: { code: string; name: string; category: string }[];
}
export interface Icd { code: string; name: string }
export interface DrugRef { code: string; name: string; activeIngredient: string; unit: string }
export interface Drug {
  id: string; code: string; name: string; activeIngredient: string; unit: string; unitPrice: number; insuranceCovered: boolean;
  minStock: number; isActive: boolean; available: number;
  batches: { lotNumber: string; expiryDate: string; onHand: number; reserved: number }[];
}
export interface StockMovement { lotNumber: string; type: string; quantity: number; balanceAfter: number; reference: string; userName: string; at: string }
export interface DispenseOrder {
  id: string; prescriptionCode: string; encounterCode: string; patientName: string; doctorName: string; status: string;
  cancelReason: string | null; dispensedBy: string | null; dispensedAt: string | null; createdAt: string;
  lines: { drugCode: string; drugName: string; unit: string; quantity: number; dosage: string; unitPrice: number;
    reservations: { lotNumber: string; expiryDate: string; quantity: number }[] }[];
}
export interface AccountSummary {
  id: string; encounterCode: string; patientCode: string; patientName: string; coveragePercent: number;
  amountDue: number; refundDue: number; hasPending: boolean; openedAt: string;
}
export interface Account {
  id: string; encounterCode: string; patientCode: string; patientName: string; coveragePercent: number; insuranceNumber: string | null;
  lines: { id: string; type: string; code: string; name: string; quantity: number; unitPrice: number; coveragePercent: number;
    amount: number; insuranceAmount: number; patientAmount: number; status: string }[];
  payments: { id: string; code: string; kind: string; method: string; amount: number; cashierName: string; createdAt: string }[];
}
export interface Price { code: string; name: string; unitPrice: number; insuranceCovered: boolean }
export interface DailyReport { date: string; paymentCount: number; collected: number; refunded: number }
