from typing import List, Optional
from pydantic import BaseModel, Field

class ContactsVault(BaseModel):
    phones: List[str] = Field(default_factory=list)
    emails: List[str] = Field(default_factory=list)
    telegram: Optional[str] = None
    whatsapp: Optional[str] = None
    github: Optional[str] = None
    linkedin: Optional[str] = None
    handles: List[str] = Field(default_factory=list)
    other_links: List[str] = Field(default_factory=list)

class DocumentsVault(BaseModel):
    inn: Optional[str] = None
    snils: Optional[str] = None
    passport: Optional[str] = None
    residence_permit: Optional[str] = None

class MaskedEntitiesVault(BaseModel):
    organizations: List[str] = Field(default_factory=list)
    addresses: List[str] = Field(default_factory=list)

class PiiVault(BaseModel):
    full_name: Optional[str] = None
    first_name: Optional[str] = None
    last_name: Optional[str] = None
    patronymic: Optional[str] = None
    birth_date: Optional[str] = None
    age: Optional[int] = None
    contacts: ContactsVault = Field(default_factory=ContactsVault)
    documents: DocumentsVault = Field(default_factory=DocumentsVault)
    masked_entities: MaskedEntitiesVault = Field(default_factory=MaskedEntitiesVault)

class AnonymizeRequest(BaseModel):
    text: str = Field(..., min_length=1, description="Сырой текст резюме из PDF")

class AnonymizeResponse(BaseModel):
    anonymized_text: str = Field(..., description="Обезличенный текст с нумерацией [ОРГАНИЗАЦИЯ_N]")
    entities: PiiVault = Field(..., description="Хранилище персональных данных")

class HealthResponse(BaseModel):
    status: str
    version: str