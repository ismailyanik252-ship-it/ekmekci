-- =========================================================================
-- EKMEKÇİ — SUPABASE GÜVENLİK (RLS + TOKEN + RPC) VE SİLME EŞİTLEME KURULUMU
-- =========================================================================
-- Bu script hem sıfırdan kurulumda hem de mevcut Supabase projesini
-- güncellemek için güvenle tekrar tekrar çalıştırılabilir (idempotent).
-- =========================================================================

create extension if not exists pgcrypto;

-- 1. İŞLETMELER TABLOSU VE GÜVENLİ OTURUM TOKEN SÜTUNLARI
create table if not exists public.isletmeler (
    isletme_id text primary key,
    firin_adi text not null,
    servis_kodu text not null unique,
    patron_pin_hash text not null,
    yetki_gecmis_degistir boolean not null default true,
    yetki_zam_yap boolean not null default true,
    yetki_fiyat_degistir boolean not null default true,
    yetki_musteri_yonetim boolean not null default true,
    yetki_urun_yonetim boolean not null default true,
    yetki_kontrol_rapor boolean not null default true,
    patron_token text not null default encode(gen_random_bytes(24), 'hex'),
    servis_token text not null default encode(gen_random_bytes(24), 'hex'),
    guncellenme_tarihi timestamptz not null default now()
);

alter table public.isletmeler add column if not exists patron_token text not null default encode(gen_random_bytes(24), 'hex');
alter table public.isletmeler add column if not exists servis_token text not null default encode(gen_random_bytes(24), 'hex');
alter table public.isletmeler add column if not exists yetki_musteri_yonetim boolean not null default true;
alter table public.isletmeler add column if not exists yetki_urun_yonetim boolean not null default true;
alter table public.isletmeler add column if not exists yetki_kontrol_rapor boolean not null default true;
alter table public.isletmeler alter column yetki_zam_yap set default true;
alter table public.isletmeler alter column yetki_fiyat_degistir set default true;

-- 2. CİHAZLAR ARASI SİLME EŞİTLEME TABLOSU (Zombi kayıtları önler)
create table if not exists public.silinen_kayitlar (
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tablo_adi text not null,
    sync_id text not null,
    silinme_tarihi timestamptz not null default now(),
    primary key (isletme_id, tablo_adi, sync_id)
);

-- 3. SERVİS TABLOLARI
create table if not exists public.urun_cesidi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.urun (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    cesit_sync_id text not null default '',
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.musteri_grubu (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.musteri (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    grup_sync_id text not null default '',
    sira_no integer not null default 0,
    devreden_borc numeric not null default 0,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.musteri_urun_ayar (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    musteri_sync_id text not null,
    urun_sync_id text not null,
    aktif_mi boolean not null default false,
    iade_alinir_mi boolean not null default false,
    ozel_fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.musteri_fiyat_gecmisi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    musteri_sync_id text not null,
    urun_sync_id text not null,
    baslangic_tarihi text not null,
    fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.gunluk_satis (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    musteri_sync_id text not null,
    urun_sync_id text not null,
    verilen_adet integer not null default 0,
    verilen_detay text not null default '',
    iade_adet integer not null default 0,
    birim_fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.tahsilat (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    musteri_sync_id text not null,
    tutar numeric not null default 0,
    odeme_tipi text not null default 'Nakit',
    not_metni text not null default '',
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.degisiklik_bildirimi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    yapan_kisi text not null default '',
    islem_tarihi timestamptz not null default now(),
    hedef_tarih text not null,
    kategori text not null default '',
    baslik text not null default '',
    eski_deger text not null default '',
    yeni_deger text not null default '',
    okundu_mu boolean not null default false,
    guncellenme_tarihi timestamptz not null default now()
);

-- 4. ANA KASA TABLOLARI (SADECE PATRON TOKEN'I İLE ERİŞİLİR)
create table if not exists public.gunluk_kasa_gelir (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    tezgah_nakit numeric not null default 0,
    tezgah_pos numeric not null default 0,
    tezgah_iban numeric not null default 0,
    not_metni text not null default '',
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.kasa_urun_cesidi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.kasa_urun (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    cesit_sync_id text not null default '',
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.tedarikci (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    sira_no integer not null default 0,
    devreden_borc numeric not null default 0,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.tedarikci_urun_ayar (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tedarikci_sync_id text not null,
    kasa_urun_sync_id text not null,
    aktif_mi boolean not null default false,
    iade_alinir_mi boolean not null default true,
    ozel_fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.tedarikci_fiyat_gecmisi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tedarikci_sync_id text not null,
    kasa_urun_sync_id text not null,
    baslangic_tarihi text not null,
    fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.gelen_urun_kayit (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    tedarikci_sync_id text not null,
    kasa_urun_sync_id text not null,
    gelen_adet integer not null default 0,
    gelen_detay text not null default '',
    iade_adet integer not null default 0,
    birim_fiyat numeric not null default 0,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.tedarikci_odeme (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    tedarikci_sync_id text not null,
    tutar numeric not null default 0,
    odeme_tipi text not null default 'Nakit',
    not_metni text not null default '',
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.calisan (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    gorev text not null default '',
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.calisan_odeme (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    calisan_sync_id text not null,
    tur text not null default 'Ödeme',
    tutar numeric not null default 0,
    odeme_tipi text not null default 'Nakit',
    not_metni text not null default '',
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.gider_kategorisi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.gider_kaydi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    kategori_sync_id text not null default '',
    gecici_mi boolean not null default false,
    aciklama text not null default '',
    tutar numeric not null default 0,
    odeme_tipi text not null default 'Nakit',
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.veresiye_kisi (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    ad text not null,
    onceki_borc numeric not null default 0,
    not_metni text not null default '',
    aktif_mi boolean not null default true,
    guncellenme_tarihi timestamptz not null default now()
);

create table if not exists public.veresiye_hareket (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    tarih text not null,
    veresiye_kisi_sync_id text not null,
    tur text not null default 'Borç',
    tutar numeric not null default 0,
    not_metni text not null default '',
    guncellenme_tarihi timestamptz not null default now()
);

-- İndeksler
create index if not exists idx_silinen_isletme on public.silinen_kayitlar(isletme_id);
create index if not exists idx_urun_cesidi_isletme on public.urun_cesidi(isletme_id);
create index if not exists idx_urun_isletme on public.urun(isletme_id);
create index if not exists idx_musteri_grubu_isletme on public.musteri_grubu(isletme_id);
create index if not exists idx_musteri_isletme on public.musteri(isletme_id);
create index if not exists idx_musteri_urun_ayar_isletme on public.musteri_urun_ayar(isletme_id);
create index if not exists idx_musteri_fiyat_isletme on public.musteri_fiyat_gecmisi(isletme_id);
create index if not exists idx_gunluk_satis_isletme on public.gunluk_satis(isletme_id);
create index if not exists idx_tahsilat_isletme on public.tahsilat(isletme_id);
create index if not exists idx_bildirim_isletme on public.degisiklik_bildirimi(isletme_id);
create index if not exists idx_kasa_gelir_isletme on public.gunluk_kasa_gelir(isletme_id);
create index if not exists idx_tedarikci_isletme on public.tedarikci(isletme_id);
create index if not exists idx_gelen_urun_isletme on public.gelen_urun_kayit(isletme_id);
create index if not exists idx_tedarikci_odeme_isletme on public.tedarikci_odeme(isletme_id);
create index if not exists idx_calisan_odeme_isletme on public.calisan_odeme(isletme_id);
create index if not exists idx_gider_kaydi_isletme on public.gider_kaydi(isletme_id);
create index if not exists idx_veresiye_kisi_isletme on public.veresiye_kisi(isletme_id);
create index if not exists idx_veresiye_hareket_isletme on public.veresiye_hareket(isletme_id);

-- =========================================================================
-- 5. GÜVENLİ TOKEN DOĞRULAMA YARDIMCI FONKSİYONLARI (SECURITY DEFINER)
-- =========================================================================
create or replace function public.ekmekci_token()
returns text
language sql
set search_path = public
stable
as $$
    select coalesce((current_setting('request.headers', true)::json ->> 'x-ekmekci-token'), '');
$$;

create or replace function public.ekmekci_patron_mu(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select exists (
        select 1 from public.isletmeler
        where isletme_id = p_isletme_id
          and patron_token = public.ekmekci_token()
          and length(patron_token) >= 16
    );
$$;

create or replace function public.ekmekci_uyesi_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select exists (
        select 1 from public.isletmeler
        where isletme_id = p_isletme_id
          and (
              (patron_token = public.ekmekci_token() and length(patron_token) >= 16)
              or (servis_token = public.ekmekci_token() and length(servis_token) >= 16)
          )
    );
$$;

-- =========================================================================
-- 6. GÜVENLİ GİRİŞ VE AYAR RPC FONKSİYONLARI (PIN HASH ASLA DIŞARI ÇIKMAZ!)
-- =========================================================================
create or replace function public.rpc_yeni_firin_olustur(
    p_isletme_id text,
    p_firin_adi text,
    p_servis_kodu text,
    p_patron_pin_hash text
)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_patron_token text;
    v_servis_token text;
    v_kod text;
begin
    if exists (select 1 from public.isletmeler where lower(trim(firin_adi)) = lower(trim(p_firin_adi))) then
        return jsonb_build_object('ok', false, 'hata', 'Bu isimde bir fırın zaten kayıtlı.');
    end if;

    v_kod := upper(trim(p_servis_kodu));
    while exists (select 1 from public.isletmeler where upper(trim(servis_kodu)) = v_kod) loop
        v_kod := upper(
            substr(encode(gen_random_bytes(6), 'hex'), 1, 4) || '-' ||
            substr(encode(gen_random_bytes(6), 'hex'), 5, 4) || '-' ||
            substr(encode(gen_random_bytes(6), 'hex'), 9, 4)
        );
    end loop;

    v_patron_token := encode(gen_random_bytes(24), 'hex');
    v_servis_token := encode(gen_random_bytes(24), 'hex');

    insert into public.isletmeler (
        isletme_id, firin_adi, servis_kodu, patron_pin_hash,
        yetki_gecmis_degistir, yetki_zam_yap, yetki_fiyat_degistir,
        yetki_musteri_yonetim, yetki_urun_yonetim, yetki_kontrol_rapor,
        patron_token, servis_token, guncellenme_tarihi
    ) values (
        p_isletme_id, trim(p_firin_adi), v_kod, p_patron_pin_hash,
        true, true, true,
        true, true, true,
        v_patron_token, v_servis_token, now()
    );

    return jsonb_build_object(
        'ok', true,
        'isletme_id', p_isletme_id,
        'firin_adi', trim(p_firin_adi),
        'servis_kodu', v_kod,
        'oturum_token', v_patron_token,
        'yetki_gecmis_degistir', true,
        'yetki_zam_yap', true,
        'yetki_fiyat_degistir', true,
        'yetki_musteri_yonetim', true,
        'yetki_urun_yonetim', true,
        'yetki_kontrol_rapor', true
    );
end;
$$;

create or replace function public.rpc_patron_giris(
    p_firin_adi text,
    p_patron_pin_hash text
)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_row public.isletmeler%rowtype;
begin
    select * into v_row
    from public.isletmeler
    where lower(trim(firin_adi)) = lower(trim(p_firin_adi))
    limit 1;

    if not found then
        return jsonb_build_object('ok', false, 'hata', 'Bu isimde kayıtlı bir fırın bulunamadı.');
    end if;

    if v_row.patron_pin_hash <> p_patron_pin_hash then
        return jsonb_build_object('ok', false, 'hata', 'Patron şifresi / PIN hatalı.');
    end if;

    return jsonb_build_object(
        'ok', true,
        'isletme_id', v_row.isletme_id,
        'firin_adi', v_row.firin_adi,
        'servis_kodu', v_row.servis_kodu,
        'oturum_token', v_row.patron_token,
        'yetki_gecmis_degistir', v_row.yetki_gecmis_degistir,
        'yetki_zam_yap', v_row.yetki_zam_yap,
        'yetki_fiyat_degistir', v_row.yetki_fiyat_degistir,
        'yetki_musteri_yonetim', v_row.yetki_musteri_yonetim,
        'yetki_urun_yonetim', v_row.yetki_urun_yonetim,
        'yetki_kontrol_rapor', v_row.yetki_kontrol_rapor
    );
end;
$$;

create or replace function public.rpc_servisci_giris(p_servis_kodu text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_row public.isletmeler%rowtype;
begin
    select * into v_row
    from public.isletmeler
    where upper(trim(servis_kodu)) = upper(trim(p_servis_kodu))
    limit 1;

    if not found then
        return jsonb_build_object('ok', false, 'hata', 'Bu servis koduna ait bir fırın bulunamadı. Kodu kontrol edin.');
    end if;

    return jsonb_build_object(
        'ok', true,
        'isletme_id', v_row.isletme_id,
        'firin_adi', v_row.firin_adi,
        'servis_kodu', v_row.servis_kodu,
        'oturum_token', v_row.servis_token,
        'yetki_gecmis_degistir', v_row.yetki_gecmis_degistir,
        'yetki_zam_yap', v_row.yetki_zam_yap,
        'yetki_fiyat_degistir', v_row.yetki_fiyat_degistir,
        'yetki_musteri_yonetim', v_row.yetki_musteri_yonetim,
        'yetki_urun_yonetim', v_row.yetki_urun_yonetim,
        'yetki_kontrol_rapor', v_row.yetki_kontrol_rapor
    );
end;
$$;

drop function if exists public.rpc_patron_ayar_guncelle(text, text, boolean, boolean, boolean, boolean);

create or replace function public.rpc_patron_ayar_guncelle(
    p_isletme_id text,
    p_servis_kodu text,
    p_yetki_gecmis boolean,
    p_yetki_zam boolean,
    p_yetki_fiyat boolean,
    p_yetki_musteri boolean default true,
    p_yetki_urun boolean default true,
    p_yetki_kontrol boolean default true,
    p_kodu_yenile boolean default false
)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_yeni_servis_token text;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem: geçersiz patron oturumu.');
    end if;

    if p_kodu_yenile then
        v_yeni_servis_token := encode(gen_random_bytes(24), 'hex');
        update public.isletmeler
        set servis_kodu = upper(trim(p_servis_kodu)),
            servis_token = v_yeni_servis_token,
            yetki_gecmis_degistir = p_yetki_gecmis,
            yetki_zam_yap = p_yetki_zam,
            yetki_fiyat_degistir = p_yetki_fiyat,
            yetki_musteri_yonetim = p_yetki_musteri,
            yetki_urun_yonetim = p_yetki_urun,
            yetki_kontrol_rapor = p_yetki_kontrol,
            guncellenme_tarihi = now()
        where isletme_id = p_isletme_id;
    else
        update public.isletmeler
        set yetki_gecmis_degistir = p_yetki_gecmis,
            yetki_zam_yap = p_yetki_zam,
            yetki_fiyat_degistir = p_yetki_fiyat,
            yetki_musteri_yonetim = p_yetki_musteri,
            yetki_urun_yonetim = p_yetki_urun,
            yetki_kontrol_rapor = p_yetki_kontrol,
            guncellenme_tarihi = now()
        where isletme_id = p_isletme_id;
    end if;

    return jsonb_build_object('ok', true);
end;
$$;

create or replace function public.rpc_servisci_durum_getir(p_isletme_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_row public.isletmeler%rowtype;
begin
    select * into v_row
    from public.isletmeler
    where isletme_id = p_isletme_id
      and servis_token = public.ekmekci_token()
      and length(servis_token) >= 16
    limit 1;

    if not found then
        return jsonb_build_object('ok', false, 'kod_iptal', true);
    end if;

    return jsonb_build_object(
        'ok', true,
        'firin_adi', v_row.firin_adi,
        'servis_kodu', v_row.servis_kodu,
        'yetki_gecmis_degistir', v_row.yetki_gecmis_degistir,
        'yetki_zam_yap', v_row.yetki_zam_yap,
        'yetki_fiyat_degistir', v_row.yetki_fiyat_degistir,
        'yetki_musteri_yonetim', v_row.yetki_musteri_yonetim,
        'yetki_urun_yonetim', v_row.yetki_urun_yonetim,
        'yetki_kontrol_rapor', v_row.yetki_kontrol_rapor
    );
end;
$$;

-- =========================================================================
-- 7. TÜM TABLOLARDA GERÇEK RLS (SATIR DÜZEYİ GÜVENLİK) POLİTİKALARI
-- =========================================================================
-- isletmeler tablosu doğrudan erişime TAMAMEN KAPALI (sadece yukarıdaki RPC'ler erişir!)
alter table public.isletmeler enable row level security;
drop policy if exists "isletmeler_kilitli" on public.isletmeler;

-- Servis + Silme tabloları: sadece o fırının Patron veya Servisçi token'ı erişebilir
do $$
declare
    t text;
begin
    foreach t in array array[
        'silinen_kayitlar', 'urun_cesidi', 'urun', 'musteri_grubu', 'musteri',
        'musteri_urun_ayar', 'musteri_fiyat_gecmisi', 'gunluk_satis',
        'tahsilat', 'degisiklik_bildirimi'
    ] loop
        execute format('alter table public.%I enable row level security;', t);
        execute format('drop policy if exists "ekmekci_uye_erisim" on public.%I;', t);
        execute format(
            'create policy "ekmekci_uye_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_uyesi_mi(isletme_id)) with check (public.ekmekci_uyesi_mi(isletme_id));',
            t
        );
    end loop;
end $$;

-- Ana Kasa tabloları: SADECE o fırının PATRON token'ı erişebilir (Servisçi token'ı ASLA okuyamaz!)
do $$
declare
    t text;
begin
    foreach t in array array[
        'gunluk_kasa_gelir', 'kasa_urun_cesidi', 'kasa_urun', 'tedarikci',
        'tedarikci_urun_ayar', 'tedarikci_fiyat_gecmisi', 'gelen_urun_kayit',
        'tedarikci_odeme', 'calisan', 'calisan_odeme', 'gider_kategorisi', 'gider_kaydi',
        'veresiye_kisi', 'veresiye_hareket'
    ] loop
        execute format('alter table public.%I enable row level security;', t);
        execute format('drop policy if exists "ekmekci_patron_erisim" on public.%I;', t);
        execute format(
            'create policy "ekmekci_patron_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_patron_mu(isletme_id)) with check (public.ekmekci_patron_mu(isletme_id));',
            t
        );
    end loop;
end $$;

-- Yetkiler (anon sadece RLS'den geçen satırlara ve 5 RPC fonksiyonuna erişebilir)
grant usage on schema public to anon, authenticated;
grant select, insert, update, delete on all tables in schema public to anon, authenticated;
revoke all on public.isletmeler from anon, authenticated;
grant execute on function public.rpc_yeni_firin_olustur(text, text, text, text) to anon, authenticated;
grant execute on function public.rpc_patron_giris(text, text) to anon, authenticated;
grant execute on function public.rpc_servisci_giris(text) to anon, authenticated;
grant execute on function public.rpc_patron_ayar_guncelle(text, text, boolean, boolean, boolean, boolean, boolean, boolean, boolean) to anon, authenticated;
grant execute on function public.rpc_servisci_durum_getir(text) to anon, authenticated;

-- =========================================================================
-- 8. OTOMATİK SÜRÜM KONTROLÜ TABLOSU (HERKESE SADECE OKUMA, YAZMA KAPALI)
-- =========================================================================
create table if not exists public.uygulama_surum (
    platform text primary key,
    surum_kodu integer not null default 1,
    surum_adi text not null default '1.0',
    indirme_url text not null default '',
    yama_url text not null default '',
    notlar text not null default '',
    zorunlu_mu boolean not null default false,
    guncellenme_tarihi timestamptz not null default now()
);
alter table public.uygulama_surum add column if not exists yama_url text not null default '';

alter table public.uygulama_surum enable row level security;
drop policy if exists "uygulama_surum_herkese_okuma" on public.uygulama_surum;
create policy "uygulama_surum_herkese_okuma"
on public.uygulama_surum
for select
to anon, authenticated
using (true);
grant select on public.uygulama_surum to anon, authenticated;


-- =========================================================================
-- EKMEKÃ‡Ä° â€” SUPABASE V2 GÃœNCELLEME (KÃœSÃœRAT SÄ°LME + PERSONEL/KASÄ°YER + Ä°ÅLEM GÃœNLÃœÄÃœ)
-- =========================================================================
-- Mevcut canlÄ± verileri bozmadan gÃ¼venle tekrar tekrar Ã§alÄ±ÅŸtÄ±rÄ±labilir (idempotent).
-- =========================================================================

-- 1. KÃ¼sÃ¼rat silme sÃ¼tunlarÄ± (Tahsilat & TedarikÃ§i Ã–deme)
alter table public.tahsilat add column if not exists kusurat_silinen numeric not null default 0;
alter table public.tedarikci_odeme add column if not exists kusurat_silinen numeric not null default 0;

-- 2. KapsamlÄ± Ä°ÅŸlem GÃ¼nlÃ¼ÄŸÃ¼ sÃ¼tunlarÄ± & indeksleri (degisiklik_bildirimi)
alter table public.degisiklik_bildirimi add column if not exists rol text not null default '';
alter table public.degisiklik_bildirimi add column if not exists modul text not null default 'Servis';
alter table public.degisiklik_bildirimi add column if not exists kritik_mi boolean not null default true;

create index if not exists idx_bildirim_isletme_tarih on public.degisiklik_bildirimi(isletme_id, islem_tarihi desc);
create index if not exists idx_bildirim_isletme_guncelleme on public.degisiklik_bildirimi(isletme_id, guncellenme_tarihi);

-- 3. Ã‡oklu Ä°simli Personel HesaplarÄ± (ServisÃ§i + Kasiyer)
create table if not exists public.personel_hesap (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    rol text not null check (rol in ('Servisci', 'Kasiyer')),
    ad text not null,
    kod text not null unique,
    oturum_token text not null default encode(gen_random_bytes(24), 'hex'),
    oturum_aktif boolean not null default false,
    aktif_mi boolean not null default true,
    -- ServisÃ§i Yetkileri (10)
    yetki_satis_iade boolean not null default true,
    yetki_tahsilat boolean not null default true,
    yetki_kusurat_sil boolean not null default true,
    yetki_gecmis_degistir boolean not null default true,
    yetki_kontrol_rapor boolean not null default true,
    yetki_musteri_yonetim boolean not null default true,
    yetki_devreden_borc boolean not null default true,
    yetki_fiyat_degistir boolean not null default true,
    yetki_zam_yap boolean not null default true,
    yetki_urun_yonetim boolean not null default true,
    -- Kasiyer Yetkileri (12 â€” yetki_kusurat_sil ve yetki_gecmis_degistir ortak)
    yetki_tezgah_gelir boolean not null default true,
    yetki_gelen_urun boolean not null default true,
    yetki_tedarikci_odeme boolean not null default true,
    yetki_tedarikci_yonetim boolean not null default true,
    yetki_tedarikci_fiyat boolean not null default true,
    yetki_kasa_urun_yonetim boolean not null default true,
    yetki_calisan boolean not null default true,
    yetki_gider boolean not null default true,
    yetki_veresiye boolean not null default true,
    yetki_kasa_kontrol boolean not null default true,
    son_giris_tarihi timestamptz,
    guncellenme_tarihi timestamptz not null default now()
);

create index if not exists idx_personel_isletme_rol on public.personel_hesap(isletme_id, rol);
create index if not exists idx_personel_token on public.personel_hesap(oturum_token);

alter table public.personel_hesap enable row level security;
revoke all on public.personel_hesap from anon, authenticated;

-- 4. GÃ¼ncel Token DoÄŸrulama FonksiyonlarÄ± (Patron + ServisÃ§i + Kasiyer)
create or replace function public.ekmekci_uyesi_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select exists (
        select 1 from public.isletmeler
        where isletme_id = p_isletme_id
          and (
              (patron_token = public.ekmekci_token() and length(patron_token) >= 16)
              or (servis_token = public.ekmekci_token() and length(servis_token) >= 16)
          )
    )
    or exists (
        select 1 from public.personel_hesap
        where isletme_id = p_isletme_id
          and rol = 'Servisci'
          and aktif_mi = true
          and oturum_aktif = true
          and oturum_token = public.ekmekci_token()
          and length(oturum_token) >= 16
    );
$$;

create or replace function public.ekmekci_kasa_erisimi_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select public.ekmekci_patron_mu(p_isletme_id)
    or exists (
        select 1 from public.personel_hesap
        where isletme_id = p_isletme_id
          and rol = 'Kasiyer'
          and aktif_mi = true
          and oturum_aktif = true
          and oturum_token = public.ekmekci_token()
          and length(oturum_token) >= 16
    );
$$;

create or replace function public.ekmekci_herhangi_uye_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select public.ekmekci_uyesi_mi(p_isletme_id)
        or public.ekmekci_kasa_erisimi_mi(p_isletme_id);
$$;

-- 5. RLS PolitikalarÄ±nÄ± GÃ¼ncelle
-- Ana Kasa tablolarÄ±: Patron veya aktif Kasiyer eriÅŸebilir (ServisÃ§i ASLA eriÅŸemez)
do $$
declare
    t text;
begin
    foreach t in array array[
        'gunluk_kasa_gelir', 'kasa_urun_cesidi', 'kasa_urun', 'tedarikci',
        'tedarikci_urun_ayar', 'tedarikci_fiyat_gecmisi', 'gelen_urun_kayit',
        'tedarikci_odeme', 'calisan', 'calisan_odeme', 'gider_kategorisi', 'gider_kaydi',
        'veresiye_kisi', 'veresiye_hareket'
    ] loop
        execute format('drop policy if exists "ekmekci_patron_erisim" on public.%I;', t);
        execute format('drop policy if exists "ekmekci_kasa_erisim" on public.%I;', t);
        execute format(
            'create policy "ekmekci_kasa_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_kasa_erisimi_mi(isletme_id)) with check (public.ekmekci_kasa_erisimi_mi(isletme_id));',
            t
        );
    end loop;
end $$;

-- PaylaÅŸÄ±lan tablolar (silinen_kayitlar & degisiklik_bildirimi): Patron, ServisÃ§i ve Kasiyer eriÅŸebilir
do $$
declare
    t text;
begin
    foreach t in array array['silinen_kayitlar', 'degisiklik_bildirimi'] loop
        execute format('drop policy if exists "ekmekci_uye_erisim" on public.%I;', t);
        execute format('drop policy if exists "ekmekci_ortak_erisim" on public.%I;', t);
        execute format(
            'create policy "ekmekci_ortak_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_herhangi_uye_mi(isletme_id)) with check (public.ekmekci_herhangi_uye_mi(isletme_id));',
            t
        );
    end loop;
end $$;

-- Kasiyer GÃ¼nlÃ¼k Kasa ekranÄ±nda servis tahsilat toplamÄ±nÄ± gÃ¶rebilsin (salt okunur SELECT)
drop policy if exists "ekmekci_kasiyer_tahsilat_oku" on public.tahsilat;
create policy "ekmekci_kasiyer_tahsilat_oku"
on public.tahsilat
for select
to anon, authenticated
using (public.ekmekci_kasa_erisimi_mi(isletme_id));

-- 6. Yeni Personel YardÄ±mcÄ± + RPC FonksiyonlarÄ±
create or replace function public.ekmekci_personel_json(p public.personel_hesap, p_token_dahil boolean default false)
returns jsonb
language plpgsql
stable
set search_path = public
as $$
declare
    v_res jsonb;
begin
    v_res := jsonb_build_object(
        'sync_id', p.sync_id,
        'isletme_id', p.isletme_id,
        'rol', p.rol,
        'ad', p.ad,
        'kod', p.kod,
        'oturum_aktif', p.oturum_aktif,
        'aktif_mi', p.aktif_mi,
        'yetki_satis_iade', p.yetki_satis_iade,
        'yetki_tahsilat', p.yetki_tahsilat,
        'yetki_kusurat_sil', p.yetki_kusurat_sil,
        'yetki_gecmis_degistir', p.yetki_gecmis_degistir,
        'yetki_kontrol_rapor', p.yetki_kontrol_rapor,
        'yetki_musteri_yonetim', p.yetki_musteri_yonetim,
        'yetki_devreden_borc', p.yetki_devreden_borc,
        'yetki_fiyat_degistir', p.yetki_fiyat_degistir,
        'yetki_zam_yap', p.yetki_zam_yap,
        'yetki_urun_yonetim', p.yetki_urun_yonetim,
        'yetki_tezgah_gelir', p.yetki_tezgah_gelir,
        'yetki_gelen_urun', p.yetki_gelen_urun,
        'yetki_tedarikci_odeme', p.yetki_tedarikci_odeme,
        'yetki_tedarikci_yonetim', p.yetki_tedarikci_yonetim,
        'yetki_tedarikci_fiyat', p.yetki_tedarikci_fiyat,
        'yetki_kasa_urun_yonetim', p.yetki_kasa_urun_yonetim,
        'yetki_calisan', p.yetki_calisan,
        'yetki_gider', p.yetki_gider,
        'yetki_veresiye', p.yetki_veresiye,
        'yetki_kasa_kontrol', p.yetki_kasa_kontrol,
        'son_giris_tarihi', p.son_giris_tarihi,
        'guncellenme_tarihi', p.guncellenme_tarihi
    );
    if p_token_dahil then
        v_res := v_res || jsonb_build_object('oturum_token', p.oturum_token);
    end if;
    return v_res;
end;
$$;

create or replace function public.ekmekci_yeni_kod_uret(p_onek text)
returns text
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_kod text;
    v_hex text;
begin
    loop
        v_hex := upper(encode(gen_random_bytes(5), 'hex'));
        v_kod := upper(p_onek) || '-' || substr(v_hex, 1, 4) || '-' || substr(v_hex, 5, 4);
        exit when not exists (select 1 from public.personel_hesap where upper(trim(kod)) = v_kod)
              and not exists (select 1 from public.isletmeler where upper(trim(servis_kodu)) = v_kod);
    end loop;
    return v_kod;
end;
$$;

-- Tek "Personel GiriÅŸi" RPC'si (kod bazlÄ± aktiflik kontrolÃ¼ + geriye dÃ¶nÃ¼k eski servis_kodu desteÄŸi)
create or replace function public.rpc_personel_giris(p_kod text)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_p public.personel_hesap%rowtype;
    v_isl public.isletmeler%rowtype;
    v_temiz text := upper(trim(coalesce(p_kod, '')));
begin
    if length(v_temiz) < 4 then
        return jsonb_build_object('ok', false, 'hata', 'GeÃ§erli bir personel kodu girin.');
    end if;

    select * into v_p
    from public.personel_hesap
    where upper(trim(kod)) = v_temiz
    for update;

    if found then
        if not v_p.aktif_mi then
            return jsonb_build_object('ok', false, 'hata', 'Bu personel kodu patron tarafÄ±ndan pasif yapÄ±lmÄ±ÅŸ.');
        end if;
        if v_p.oturum_aktif then
            return jsonb_build_object('ok', false, 'hata', 'Bu kod ÅŸu an aktif kullanÄ±mda! AynÄ± kodla aynÄ± anda tek kiÅŸi giriÅŸ yapabilir. Cihaz deÄŸiÅŸtiyse patronun bu kiÅŸinin kodunu yenilemesi gerekir.');
        end if;

        select * into v_isl from public.isletmeler where isletme_id = v_p.isletme_id limit 1;
        if not found then
            return jsonb_build_object('ok', false, 'hata', 'BaÄŸlÄ± iÅŸletme bulunamadÄ±.');
        end if;

        update public.personel_hesap
        set oturum_aktif = true,
            son_giris_tarihi = now(),
            guncellenme_tarihi = now()
        where sync_id = v_p.sync_id
        returning * into v_p;

        return jsonb_build_object(
            'ok', true,
            'firin_adi', v_isl.firin_adi,
            'personel', public.ekmekci_personel_json(v_p, true)
        );
    end if;

    -- Eski tip iÅŸletme genel servis kodu (geriye dÃ¶nÃ¼k uyumluluk)
    select * into v_isl
    from public.isletmeler
    where upper(trim(servis_kodu)) = v_temiz
    limit 1;

    if found then
        return jsonb_build_object(
            'ok', true,
            'eski_kod_mu', true,
            'firin_adi', v_isl.firin_adi,
            'personel', jsonb_build_object(
                'sync_id', '',
                'isletme_id', v_isl.isletme_id,
                'rol', 'Servisci',
                'ad', 'ServisÃ§i',
                'kod', v_isl.servis_kodu,
                'oturum_token', v_isl.servis_token,
                'oturum_aktif', true,
                'aktif_mi', true,
                'yetki_satis_iade', true,
                'yetki_tahsilat', true,
                'yetki_kusurat_sil', true,
                'yetki_gecmis_degistir', v_isl.yetki_gecmis_degistir,
                'yetki_kontrol_rapor', v_isl.yetki_kontrol_rapor,
                'yetki_musteri_yonetim', v_isl.yetki_musteri_yonetim,
                'yetki_devreden_borc', v_isl.yetki_musteri_yonetim,
                'yetki_fiyat_degistir', v_isl.yetki_fiyat_degistir,
                'yetki_zam_yap', v_isl.yetki_zam_yap,
                'yetki_urun_yonetim', v_isl.yetki_urun_yonetim
            )
        );
    end if;

    return jsonb_build_object('ok', false, 'hata', 'Bu koda ait bir personel veya fÄ±rÄ±n bulunamadÄ±. Kodu kontrol edin.');
end;
$$;

-- Personel Ã§Ä±kÄ±ÅŸ yaptÄ±ÄŸÄ±nda kodunu tekrar giriÅŸe serbest bÄ±rak
create or replace function public.rpc_personel_cikis(p_isletme_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
begin
    update public.personel_hesap
    set oturum_aktif = false,
        guncellenme_tarihi = now()
    where isletme_id = p_isletme_id
      and oturum_token = public.ekmekci_token()
      and length(oturum_token) >= 16;

    return jsonb_build_object('ok', true);
end;
$$;

-- Personel oturum + yetki senkronizasyonu
create or replace function public.rpc_personel_durum_getir(p_isletme_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_p public.personel_hesap%rowtype;
    v_isl public.isletmeler%rowtype;
begin
    select * into v_p
    from public.personel_hesap
    where isletme_id = p_isletme_id
      and oturum_token = public.ekmekci_token()
      and length(oturum_token) >= 16
    limit 1;

    if found then
        if not v_p.aktif_mi or not v_p.oturum_aktif then
            return jsonb_build_object('ok', false, 'kod_iptal', true);
        end if;
        select * into v_isl from public.isletmeler where isletme_id = p_isletme_id limit 1;
        return jsonb_build_object(
            'ok', true,
            'firin_adi', coalesce(v_isl.firin_adi, ''),
            'personel', public.ekmekci_personel_json(v_p, false)
        );
    end if;

    -- Geriye dÃ¶nÃ¼k eski servis_token kontrolÃ¼
    select * into v_isl
    from public.isletmeler
    where isletme_id = p_isletme_id
      and servis_token = public.ekmekci_token()
      and length(servis_token) >= 16
    limit 1;

    if found then
        return jsonb_build_object(
            'ok', true,
            'firin_adi', v_isl.firin_adi,
            'personel', jsonb_build_object(
                'sync_id', '',
                'isletme_id', v_isl.isletme_id,
                'rol', 'Servisci',
                'ad', 'ServisÃ§i',
                'kod', v_isl.servis_kodu,
                'oturum_aktif', true,
                'aktif_mi', true,
                'yetki_satis_iade', true,
                'yetki_tahsilat', true,
                'yetki_kusurat_sil', true,
                'yetki_gecmis_degistir', v_isl.yetki_gecmis_degistir,
                'yetki_kontrol_rapor', v_isl.yetki_kontrol_rapor,
                'yetki_musteri_yonetim', v_isl.yetki_musteri_yonetim,
                'yetki_devreden_borc', v_isl.yetki_musteri_yonetim,
                'yetki_fiyat_degistir', v_isl.yetki_fiyat_degistir,
                'yetki_zam_yap', v_isl.yetki_zam_yap,
                'yetki_urun_yonetim', v_isl.yetki_urun_yonetim
            )
        );
    end if;

    return jsonb_build_object('ok', false, 'kod_iptal', true);
end;
$$;

-- Patron: Personel listele
create or replace function public.rpc_personel_listele(p_isletme_id text, p_rol text default null)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_liste jsonb;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz iÅŸlem: geÃ§ersiz patron oturumu.');
    end if;

    select coalesce(jsonb_agg(public.ekmekci_personel_json(p, false) order by p.aktif_mi desc, lower(p.ad)), '[]'::jsonb)
    into v_liste
    from public.personel_hesap p
    where p.isletme_id = p_isletme_id
      and (p_rol is null or p_rol = '' or p.rol = p_rol);

    return jsonb_build_object('ok', true, 'liste', v_liste);
end;
$$;

-- Patron: Personel ekle veya yetkilerini/bilgilerini gÃ¼ncelle
create or replace function public.rpc_personel_kaydet(p_isletme_id text, p_veri jsonb)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_id text := trim(coalesce(p_veri ->> 'sync_id', ''));
    v_rol text := trim(coalesce(p_veri ->> 'rol', 'Servisci'));
    v_ad text := trim(coalesce(p_veri ->> 'ad', ''));
    v_kod text;
    v_row public.personel_hesap%rowtype;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz iÅŸlem: geÃ§ersiz patron oturumu.');
    end if;

    if v_rol not in ('Servisci', 'Kasiyer') then
        return jsonb_build_object('ok', false, 'hata', 'GeÃ§ersiz rol.');
    end if;

    if length(v_ad) < 2 then
        return jsonb_build_object('ok', false, 'hata', 'Personel adÄ± en az 2 karakter olmalÄ±dÄ±r.');
    end if;

    if v_id <> '' and exists (select 1 from public.personel_hesap where sync_id = v_id and isletme_id = p_isletme_id) then
        update public.personel_hesap
        set ad = v_ad,
            aktif_mi = coalesce((p_veri ->> 'aktif_mi')::boolean, aktif_mi),
            yetki_satis_iade = coalesce((p_veri ->> 'yetki_satis_iade')::boolean, yetki_satis_iade),
            yetki_tahsilat = coalesce((p_veri ->> 'yetki_tahsilat')::boolean, yetki_tahsilat),
            yetki_kusurat_sil = coalesce((p_veri ->> 'yetki_kusurat_sil')::boolean, yetki_kusurat_sil),
            yetki_gecmis_degistir = coalesce((p_veri ->> 'yetki_gecmis_degistir')::boolean, yetki_gecmis_degistir),
            yetki_kontrol_rapor = coalesce((p_veri ->> 'yetki_kontrol_rapor')::boolean, yetki_kontrol_rapor),
            yetki_musteri_yonetim = coalesce((p_veri ->> 'yetki_musteri_yonetim')::boolean, yetki_musteri_yonetim),
            yetki_devreden_borc = coalesce((p_veri ->> 'yetki_devreden_borc')::boolean, yetki_devreden_borc),
            yetki_fiyat_degistir = coalesce((p_veri ->> 'yetki_fiyat_degistir')::boolean, yetki_fiyat_degistir),
            yetki_zam_yap = coalesce((p_veri ->> 'yetki_zam_yap')::boolean, yetki_zam_yap),
            yetki_urun_yonetim = coalesce((p_veri ->> 'yetki_urun_yonetim')::boolean, yetki_urun_yonetim),
            yetki_tezgah_gelir = coalesce((p_veri ->> 'yetki_tezgah_gelir')::boolean, yetki_tezgah_gelir),
            yetki_gelen_urun = coalesce((p_veri ->> 'yetki_gelen_urun')::boolean, yetki_gelen_urun),
            yetki_tedarikci_odeme = coalesce((p_veri ->> 'yetki_tedarikci_odeme')::boolean, yetki_tedarikci_odeme),
            yetki_tedarikci_yonetim = coalesce((p_veri ->> 'yetki_tedarikci_yonetim')::boolean, yetki_tedarikci_yonetim),
            yetki_tedarikci_fiyat = coalesce((p_veri ->> 'yetki_tedarikci_fiyat')::boolean, yetki_tedarikci_fiyat),
            yetki_kasa_urun_yonetim = coalesce((p_veri ->> 'yetki_kasa_urun_yonetim')::boolean, yetki_kasa_urun_yonetim),
            yetki_calisan = coalesce((p_veri ->> 'yetki_calisan')::boolean, yetki_calisan),
            yetki_gider = coalesce((p_veri ->> 'yetki_gider')::boolean, yetki_gider),
            yetki_veresiye = coalesce((p_veri ->> 'yetki_veresiye')::boolean, yetki_veresiye),
            yetki_kasa_kontrol = coalesce((p_veri ->> 'yetki_kasa_kontrol')::boolean, yetki_kasa_kontrol),
            guncellenme_tarihi = now()
        where sync_id = v_id and isletme_id = p_isletme_id
        returning * into v_row;
    else
        if v_id = '' then
            v_id := replace(gen_random_uuid()::text, '-', '');
        end if;
        v_kod := public.ekmekci_yeni_kod_uret(case when v_rol = 'Kasiyer' then 'KSY' else 'SRV' end);

        insert into public.personel_hesap (
            sync_id, isletme_id, rol, ad, kod, oturum_token, oturum_aktif, aktif_mi,
            yetki_satis_iade, yetki_tahsilat, yetki_kusurat_sil, yetki_gecmis_degistir,
            yetki_kontrol_rapor, yetki_musteri_yonetim, yetki_devreden_borc,
            yetki_fiyat_degistir, yetki_zam_yap, yetki_urun_yonetim,
            yetki_tezgah_gelir, yetki_gelen_urun, yetki_tedarikci_odeme,
            yetki_tedarikci_yonetim, yetki_tedarikci_fiyat, yetki_kasa_urun_yonetim,
            yetki_calisan, yetki_gider, yetki_veresiye, yetki_kasa_kontrol,
            guncellenme_tarihi
        ) values (
            v_id, p_isletme_id, v_rol, v_ad, v_kod, encode(gen_random_bytes(24), 'hex'), false, true,
            coalesce((p_veri ->> 'yetki_satis_iade')::boolean, true),
            coalesce((p_veri ->> 'yetki_tahsilat')::boolean, true),
            coalesce((p_veri ->> 'yetki_kusurat_sil')::boolean, true),
            coalesce((p_veri ->> 'yetki_gecmis_degistir')::boolean, true),
            coalesce((p_veri ->> 'yetki_kontrol_rapor')::boolean, true),
            coalesce((p_veri ->> 'yetki_musteri_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_devreden_borc')::boolean, true),
            coalesce((p_veri ->> 'yetki_fiyat_degistir')::boolean, true),
            coalesce((p_veri ->> 'yetki_zam_yap')::boolean, true),
            coalesce((p_veri ->> 'yetki_urun_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_tezgah_gelir')::boolean, true),
            coalesce((p_veri ->> 'yetki_gelen_urun')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_odeme')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_fiyat')::boolean, true),
            coalesce((p_veri ->> 'yetki_kasa_urun_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_calisan')::boolean, true),
            coalesce((p_veri ->> 'yetki_gider')::boolean, true),
            coalesce((p_veri ->> 'yetki_veresiye')::boolean, true),
            coalesce((p_veri ->> 'yetki_kasa_kontrol')::boolean, true),
            now()
        )
        returning * into v_row;
    end if;

    return jsonb_build_object('ok', true, 'personel', public.ekmekci_personel_json(v_row, false));
end;
$$;

-- Patron: Kodu yenile (eski oturumu anÄ±nda kapatÄ±r, yeni cihaz giriÅŸine aÃ§ar)
create or replace function public.rpc_personel_kod_yenile(p_isletme_id text, p_personel_id text)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_row public.personel_hesap%rowtype;
    v_onek text;
    v_yeni_kod text;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz iÅŸlem: geÃ§ersiz patron oturumu.');
    end if;

    select * into v_row from public.personel_hesap where sync_id = p_personel_id and isletme_id = p_isletme_id;
    if not found then
        return jsonb_build_object('ok', false, 'hata', 'Personel bulunamadÄ±.');
    end if;

    v_onek := case when v_row.rol = 'Kasiyer' then 'KSY' else 'SRV' end;
    v_yeni_kod := public.ekmekci_yeni_kod_uret(v_onek);

    update public.personel_hesap
    set kod = v_yeni_kod,
        oturum_token = encode(gen_random_bytes(24), 'hex'),
        oturum_aktif = false,
        guncellenme_tarihi = now()
    where sync_id = p_personel_id and isletme_id = p_isletme_id
    returning * into v_row;

    return jsonb_build_object('ok', true, 'personel', public.ekmekci_personel_json(v_row, false));
end;
$$;

-- Patron: Personel sil
create or replace function public.rpc_personel_sil(p_isletme_id text, p_personel_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz iÅŸlem: geÃ§ersiz patron oturumu.');
    end if;

    delete from public.personel_hesap
    where sync_id = p_personel_id and isletme_id = p_isletme_id;

    return jsonb_build_object('ok', true);
end;
$$;

-- Patron: 90 gÃ¼nden eski iÅŸlem gÃ¼nlÃ¼ÄŸÃ¼ kayÄ±tlarÄ±nÄ± temizle
create or replace function public.rpc_eski_loglari_temizle(p_isletme_id text, p_gun integer default 90)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_silinen integer;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz iÅŸlem.');
    end if;

    delete from public.degisiklik_bildirimi
    where isletme_id = p_isletme_id
      and islem_tarihi < now() - make_interval(days => greatest(coalesce(p_gun, 90), 7));

    get diagnostics v_silinen = row_count;
    return jsonb_build_object('ok', true, 'silinen', v_silinen);
end;
$$;

-- Yetki izinleri (RPC'ler)
grant execute on function public.rpc_personel_giris(text) to anon, authenticated;
grant execute on function public.rpc_personel_cikis(text) to anon, authenticated;
grant execute on function public.rpc_personel_durum_getir(text) to anon, authenticated;
grant execute on function public.rpc_personel_listele(text, text) to anon, authenticated;
grant execute on function public.rpc_personel_kaydet(text, jsonb) to anon, authenticated;
grant execute on function public.rpc_personel_kod_yenile(text, text) to anon, authenticated;
grant execute on function public.rpc_personel_sil(text, text) to anon, authenticated;
grant execute on function public.rpc_eski_loglari_temizle(text, integer) to anon, authenticated;

