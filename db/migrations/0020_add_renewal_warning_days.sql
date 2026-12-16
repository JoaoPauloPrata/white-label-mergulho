-- Days before the re-enrollment date that the school is warned (task 047). Default 10, as in the Azulia.

alter table school_settings
    add column renewal_warning_days integer not null default 10 check (renewal_warning_days between 1 and 90);
