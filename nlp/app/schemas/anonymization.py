from typing import List, Optional
from pydantic import BaseModel, Field

class ExtractedEntities(BaseModel):
    full_name: Optional[str] = Field(None, description="Полное ФИО кандидата")
    first_name: Optional[str] = Field(None, description="Имя")
    last_name: Optional[str] = Field(None, description="Фамилия")
    patronymic: Optional[str] = Field(None, description="Отчество")
    phones: List[str] = Field(default_factory=list, description="Найденные телефоны")
    emails: List[str] = Field(default_factory=list, description="Найденные email")
    organizations: List[str] = Field(default_factory=list, description="Названия компаний")
    locations: List[str] = Field(default_factory=list, description="Города и адреса")

class AnonymizeRequest(BaseModel):
    text: str = Field(..., min_length=1, description="Сырой текст резюме из PDF")

class AnonymizeResponse(BaseModel):
    anonymized_text: str = Field(..., description="Текст с заглушками вместо ПДн")
    entities: ExtractedEntities = Field(..., description="Извлеченные персональные данные")

class HealthResponse(BaseModel):
    status: str
    version: str