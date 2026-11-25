from pydantic_settings import BaseSettings, SettingsConfigDict

class Settings(BaseSettings):
    PROJECT_NAME: str = "RecruitFlow NLP Service"
    VERSION: str = "1.0.0"
    API_V1_PREFIX: str = "/api/v1"
    
    HOST: str = "0.0.0.0"
    PORT: int = 8000
    DEBUG: bool = False

    # Маски для замены персональных данных
    MASK_NAME: str = "[ФИО]"
    MASK_PHONE: str = "[ТЕЛЕФОН]"
    MASK_EMAIL: str = "[EMAIL]"
    MASK_ORG: str = "[ОРГАНИЗАЦИЯ]"
    MASK_LOC: str = "[АДРЕС]"

    # Настройки LLM
    LLM_API_KEY: str = "api-key"
    LLM_BASE_URL: str = "https://localhost:1488/v1"
    LLM_MODEL: str = "gigachat"

    model_config = SettingsConfigDict(env_file=".env", extra="ignore")

settings = Settings()