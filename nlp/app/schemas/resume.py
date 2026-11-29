from typing import List, Optional
from pydantic import BaseModel, Field
from app.schemas.anonymization import PiiVault

class ManagementInfo(BaseModel):
    has_management_experience: bool = False
    max_team_size: Optional[int] = None
    managed_roles: List[str] = Field(default_factory=list)

class CompensationItem(BaseModel):
    amount_min: Optional[int] = None
    currency: Optional[str] = None
    period: Optional[str] = "month"
    tax_type: Optional[str] = None

class LogisticsInfo(BaseModel):
    current_city: Optional[str] = None
    current_country: Optional[str] = None
    work_formats: List[str] = Field(default_factory=list)
    relocation_targets: List[str] = Field(default_factory=list)
    citizenship: List[str] = Field(default_factory=list)
    work_permits: List[str] = Field(default_factory=list)

class ExperienceItem(BaseModel):
    company_placeholder: Optional[str] = None
    location: Optional[str] = None
    role: Optional[str] = None
    start_date: Optional[str] = None
    end_date: Optional[str] = None
    duration_months: Optional[int] = None
    key_metrics: List[str] = Field(default_factory=list)
    stack: List[str] = Field(default_factory=list)

class EducationInfo(BaseModel):
    highest_degree: Optional[str] = None
    institution: Optional[str] = None
    field_of_study: Optional[str] = None
    graduation_year: Optional[int] = None

class CategorizedSkills(BaseModel):
    languages: List[str] = Field(default_factory=list)
    databases_and_brokers: List[str] = Field(default_factory=list)
    devops_and_cloud: List[str] = Field(default_factory=list)
    architecture_and_api: List[str] = Field(default_factory=list)

class SpokenLanguage(BaseModel):
    language: str
    level: Optional[str] = None

class AiAssessment(BaseModel):
    summary: Optional[str] = None
    strengths: List[str] = Field(default_factory=list)
    risks_or_notes: List[str] = Field(default_factory=list)

class CandidateProfile(BaseModel):
    target_position: Optional[str] = None
    grade: Optional[str] = None
    total_experience_years: float = 0.0
    avg_tenure_months: Optional[int] = None
    management: ManagementInfo = Field(default_factory=ManagementInfo)
    compensation: List[CompensationItem] = Field(default_factory=list)
    logistics: LogisticsInfo = Field(default_factory=LogisticsInfo)
    domains: List[str] = Field(default_factory=list)
    experience_timeline: List[ExperienceItem] = Field(default_factory=list)
    education: EducationInfo = Field(default_factory=EducationInfo)
    certifications: List[str] = Field(default_factory=list)
    skills: CategorizedSkills = Field(default_factory=CategorizedSkills)
    spoken_languages: List[SpokenLanguage] = Field(default_factory=list)
    ai_assessment: AiAssessment = Field(default_factory=AiAssessment)

class ParsedResumeResponse(BaseModel):
    schema_version: str = "2.0"
    pii_vault: PiiVault
    candidate_profile: CandidateProfile
    anonymized_text: str